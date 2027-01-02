using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.Debugging;
using Passenger.App.Docking;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Text;

namespace Passenger.App.LiveTree;

/// <summary>What a window lends its Live Visual Tree: the tool windows' frame, the window's actions, the status bar
/// (its refusals heard at once), going to a place in a file, the editors, whose text the app's XAML places are read in,
/// a change of files as one command of Undo (a Godot value kept; null once made, else why not), a popup beside a
/// control of the window's, the Properties window, which shows the element chosen and lets it go, and the loop Pause
/// Game Loop holds where no game is followed (<see cref="IUntoldLoop"/>), and debugging what a configuration's run started.</summary>
public sealed record LiveTreeParts(DockHost Dock, ActionRegistry Actions, Action<Words> Say, Action<Words> Refuse, Action<string, TextPosition> Navigate, EditorArea Editors,
    Func<Words, IReadOnlyList<Passenger.Xaml.Features.XamlFileChange>, Task<Words?>> Change, Action<Avalonia.Controls.Control, Avalonia.Controls.Control> ShowPopup,
    Action ClosePopup, Action<Control> ShowProperties, Action<Control> LetGoOfProperties, Func<IUntoldLoop?>? UntoldLoop = null, Action<string>? DebugRun = null);

/// <summary>The window's Live Visual Tree, over the session it has: it follows the app of the Debug tab chosen, else the Godot
/// game launched last, else the app Run runs (<see cref="ProjectSession.LiveSource"/>), shows its window as a debugged app's UI comes up,
/// the element chosen in the Properties window while it follows one (<see cref="LiveDetailsView"/>),
/// a game's monitors in its status line, and asks the app for its tree
/// (again whenever its controls come and go), for the chosen control's details, for Select Element and for the outline over
/// the control chosen. While the app is paused nothing is asked, since its UI thread answers nothing: the window keeps what
/// it last had and says so, and asks again once the app runs. A UI-thread object of the window.</summary>
public sealed partial class LiveTreeController
{
    private readonly LiveTreeParts parts;
    private readonly ToolWindow window;
    private ProjectSession? session;
    private ILiveTreeSource? app;
    private DebugController? followedDebugger;
    private long? chosen;

    /// <summary>Bumped by each ask for the tree, and for details, so an answer that lands after a later ask is dropped.</summary>
    private int treeAsks;
    private int detailAsks;

    /// <summary>Bumped by each tree the game's period asks for, apart from <see cref="treeAsks"/>, which it never overtakes.</summary>
    private int followAsks;

    /// <summary>The app's tree changed while the window could not ask (paused, hidden).</summary>
    private bool stale;

    /// <summary>The property breakpoints changed while an app was paused, which its inspector hears of once it runs.</summary>
    private bool watchesStale;
    private bool syncing;
    private bool syncAgain;

    /// <summary>The chosen element's properties with a breakpoint, as its rows last showed them.</summary>
    private string watchedShown = string.Empty;

    /// <summary>The window's view once it is first shown or asked for, and what it shows, kept until then.</summary>
    private LiveTreeView? view;

    /// <summary>The element chosen as the Properties window shows it, once first shown or asked for.</summary>
    private LiveDetailsView? detailsView;
    private (Words? Message, Words? Line, bool Debugs) status;
    private (Words? Text, bool Debugs) banner;
    private AppTree? tree;
    private (ElementDetails? Details, Words? Problem) details;
    private bool picking;

    /// <summary>The splits the person dragged between the window and the one sharing its side (the Properties window, by
    /// default), for each kind of source, and where a drag is kept once the window keeps its state (<see cref="KeepSplits"/>).</summary>
    private LiveTreeState splits = new();
    private Action<LiveTreeState>? keepSplits;

    public LiveTreeController(LiveTreeParts parts)
    {
        this.parts = parts;
        window = new ToolWindow(ToolWindowIds.LiveTree, ToolWindowTitles.LiveTree, IconKeys.LiveTree, Make, ToolAnchor.RightTop)
        {
            Purpose = ToolWindowPurposes.LiveTree,
            Serves = ToolWindowServes.InspectedApps,
            Comes = ToolWindowComes.AtFirst,
            Leaves = ToolWindowLeaves.WithSession,
            Action = AppActions.ShowLiveTree,
        };
        parts.Dock.Add(window);
        window.PropertyChanged += OnWindowChanged;
        window.HalfDragged += (_, share) => KeepSplit(share);
        window.HalvesForgotten += (_, _) => ForgetSplits();
        parts.Actions.Add(new IdeAction(AppActions.SelectElement, ActionTitles.SelectElement, ActionGroups.Debug, context => IdeErrors.Observe(PickAsync(!picking)))
        {
            WhyNot = _ => WhyNotPick(),
        });
        parts.Actions.Add(new IdeAction(AppActions.LiveTreeRefresh, ActionTitles.LiveTreeRefresh, ActionGroups.Debug, context => IdeErrors.Observe(RefreshAsync()))
        {
            WhyNot = _ => WhyNotAsk(),
        });
        parts.Actions.Add(new IdeAction(AppActions.LiveTreeParts, ActionTitles.LiveTreeParts, ActionGroups.Debug, _ => LeaveOutParts(!splits.LeavesOutParts))
        {
            IsChecked = _ => splits.LeavesOutParts,
            WhyNot = _ => app is null or LiveApp { Kind: LiveAppKind.Avalonia or LiveAppKind.Wpf or LiveAppKind.WinUI } ? null : LiveTreeWords.MadeByNoTemplates(app.Name),
        });
        parts.Actions.Add(new IdeAction(AppActions.SelectIn3D, ActionTitles.SelectIn3D, ActionGroups.Debug, context => IdeErrors.Observe(PickInAsync(!pickIn3D)))
        {
            IsChecked = _ => pickIn3D,
            WhyNot = _ => app is Godot.GodotGame game ? game.EditorHolds : LiveTreeWords.PickIn3DNeedsGame,
        });
        parts.Actions.Add(new IdeAction(AppActions.PauseGameLoop, ActionTitles.PauseGameLoop, ActionGroups.Debug, context => IdeErrors.Observe(HoldLoopAsync()))
        {
            TitleIn = _ => LoopHeld ? ActionTitles.ResumeGameLoop : ActionTitles.PauseGameLoop,
            IsChecked = _ => LoopHeld,
            WhyNot = _ => WhyNotLoop(),
            Words = ["Suspend Game", "Resume Game", "Pause Play Mode"],
        });
        parts.Actions.Add(new IdeAction(AppActions.NextFrame, ActionTitles.NextFrame, ActionGroups.Debug, context => IdeErrors.Observe(StepAsync()))
        {
            WhyNot = _ => WhyNotLoop() ?? LoopRuns(app) ?? Untold?.WhyNoStep,
            Words = ["Step Frame"],
        });
        ShowState();
    }

    /// <summary>The splits kept for each kind of source (the window's state), a drag of the person's kept from now on by
    /// <paramref name="keep"/>.</summary>
    public void KeepSplits(LiveTreeState kept, Action<LiveTreeState> keep)
    {
        UiThread.Check();
        splits = kept;
        keepSplits = keep;
        FollowHalf();
        view?.LeaveOutParts(splits.LeavesOutParts);
    }

    /// <summary>What the window asks of its side's split while a source is followed: the share the person dragged for its
    /// kind; else nothing, the side then shared by what the tree and the window beside it show (<see cref="LiveTreeView"/>'s
    /// heights).</summary>
    private void FollowHalf() => window.Half = splits.SplitOf(app);

    /// <summary>A split the person dragged, kept for the kind of source shown; for none, it stands only until one is.</summary>
    private void KeepSplit(double share)
    {
        if (app is null)
        {
            return;
        }
        splits = splits.WithSplit(app, share);
        keepSplits?.Invoke(splits);
        FollowHalf();
    }

    private void LeaveOutParts(bool leaves)
    {
        splits = splits with { LeavesOutParts = leaves };
        keepSplits?.Invoke(splits);
        view?.LeaveOutParts(leaves);
    }

    /// <summary>Every split kept, for every kind of source, forgotten as Restore Default Layout forgets the person's drags.</summary>
    private void ForgetSplits()
    {
        splits = new LiveTreeState { LeavesOutParts = splits.LeavesOutParts };
        keepSplits?.Invoke(splits);
        FollowHalf();
    }

    /// <summary>The Live Visual Tree's view, built as it is asked for.</summary>
    public LiveTreeView View => view ?? (LiveTreeView)window.Content;

    /// <summary>The element chosen as the Properties window shows it, built as it is first shown or asked for.</summary>
    public LiveDetailsView DetailsView => detailsView ?? MakeDetails();

    /// <summary>The details' view, wired and showing what the controller kept for it.</summary>
    private LiveDetailsView MakeDetails()
    {
        LiveDetailsView made = detailsView = new LiveDetailsView();
        made.GoToRequested += (_, place) => GoTo(place);
        made.BreakRequested += (_, value) => ToggleBreak(value);
        made.Watched = value => details.Details is { } shown && Debugged() is { } debugged && session!.Debug.Breakpoints.FindProperty(debugged, shown.Id, value.Name) is not null;
        made.WhyNotBreak = () => app is not LiveApp live ? LiveTreeWords.BreakWatchesApps
            : live.WhyNotWatched ?? (Debugged() is { State: not DebugState.Ended } ? null : LiveTreeWords.BreakNeedsDebugger);
        made.WhyNotEdit = value => app is ILiveTreeValues values && details.Details is { } shown ? values.WhyNotSet(shown.Id, value) : LiveTreeWords.OnlyGamesSet;
        made.ValueSet += (_, set) => IdeErrors.Observe(SetAsync(set.Value, set.Text));
        made.NotEdited += (_, why) => parts.Refuse(why);
        made.PropertiesAlone = app is ILiveScene;
        made.Cells = app is Godot.IGodotValues tuned ? new Godot.GodotValueCells(tuned, this) : null;
        made.ShowDetails(details.Details, details.Problem);
        made.ShowFailures(FailuresOf(details.Details));
        ShowKeepAll();
        return made;
    }

    /// <summary>The element chosen shown in the Properties window, which shows itself beside the tree the first time.</summary>
    private void ShowInProperties() => parts.ShowProperties(DetailsView);

    /// <summary>The view, as it is first shown or asked for, wired and showing what the controller kept for it.</summary>
    private LiveTreeView Make()
    {
        LiveTreeView made = view = new LiveTreeView();
        made.ElementChosen += (_, id) => IdeErrors.Observe(ChooseAsync(id));
        made.TextsWanted += (_, elements) => IdeErrors.Observe(TellTextsAsync(made, elements));
        made.DebugRequested += (_, _) =>
        {
            if ((session?.RunOf(app) ?? session?.Watched) is { } name)
            {
                parts.DebugRun?.Invoke(name);
            }
        };
        made.PickRequested += (_, on) => IdeErrors.Observe(PickAsync(on));
        made.RefreshRequested += (_, _) =>
        {
            if (parts.Actions.Run(AppActions.LiveTreeRefresh) is { } why)
            {
                parts.Refuse(why);
            }
        };
        made.PartsRequested += (_, _) =>
        {
            if (parts.Actions.Run(AppActions.LiveTreeParts) is { } why)
            {
                parts.Refuse(why);
            }
        };
        made.LeaveOutParts(splits.LeavesOutParts);
        made.GoToRequested += (_, place) => GoTo(place);
        made.SourceOf = id => details.Details is { Source: { } source } shown && shown.Id == id ? source : null;
        made.PropertiesRequested += (_, _) =>
        {
            ShowInProperties();
            parts.Dock.PlaceBeside(ToolWindowIds.Properties, window.Id, ToolWindowIds.Game);
            if (parts.Actions.Run(AppActions.ShowProperties) is { } why)
            {
                parts.Refuse(why);
            }
        };
        made.ShowAside(unkept);
        made.ShowTree(tree);
        if (chosen is long id && tree is not null)
        {
            made.Choose(id);
        }
        made.ShowStatus(status.Message, status.Line, status.Debugs);
        made.ShowBanner(banner.Text, banner.Debugs);
        made.ShowMonitors(monitorsShown, MonitorsComing);
        made.ShowCharts(charting && app is IMonitoredGame ? monitorCharts : null);
        made.ChartsRequested += (_, show) =>
        {
            charting = show;
            FollowCharts();
        };
        made.SelectElement.IsChecked = picking;
        made.ShowGame(app is ILiveGame, app is ILiveGame { LoopHeld: true }, LoopRuns(app), app is Godot.GodotGame);
        made.ShowPickIn(pickIn3D);
        made.PickInChosen += (_, in3D) => IdeErrors.Observe(PickInAsync(in3D));
        made.LoopRequested += (_, action) =>
        {
            if (parts.Actions.Run(action) is { } why)
            {
                parts.Refuse(why);
            }
        };
        made.SourceChosen += (_, at) =>
        {
            if (session is { LiveApp: null } current && at < current.Games.Count)
            {
                current.ChooseGame(current.Games[at]);
            }
        };
        ShowSources();
        return made;
    }

    private void ShowStatus(Words? message, Words? line, bool debugs = false)
    {
        status = (message, line, debugs);
        view?.ShowStatus(message, line, debugs);
    }

    /// <summary>The game's monitors as last shown, or null.</summary>
    private Words? monitorsShown;

    private void ShowMonitors(Words? text)
    {
        monitorsShown = text;
        view?.ShowMonitors(text, MonitorsComing);
    }

    /// <summary>Whether a game followed is still to send its first monitors, which come a second after it connects.</summary>
    private bool MonitorsComing => monitorsShown is null && app is IMonitoredGame { State: LiveAppState.Waiting or LiveAppState.Connected };

    private void ShowBanner(Words? text, bool debugs = false)
    {
        banner = (text, debugs);
        view?.ShowBanner(text, debugs);
    }

    /// <summary>Whether the app followed was started with Run, no debugger on it.</summary>
    public bool Undebugged => session?.RunOf(app) is not null;

    /// <summary>Whether the window shows, so what it follows may be asked.</summary>
    public bool IsShown => window.IsShown;

    /// <summary>The window came or went, or what it follows from a run.</summary>
    public event EventHandler? ShownChanged;

    private void ShowTree(AppTree? shown)
    {
        tree = shown;
        if (shown is not null && app is Godot.GodotGame && !pickChosen)
        {
            ShowPickIn(Has3D(shown));
        }
        view?.ShowTree(shown);
    }

    private void ShowDetails(ElementDetails? shown, Words? problem)
    {
        details = (shown, problem);
        detailsView?.ShowDetails(shown, problem);
        detailsView?.ShowFailures(FailuresOf(shown));
    }

    /// <summary>A binding failed in the app: the control chosen shows it among its own once it is that control's.</summary>
    private void OnBindingFailed(object? sender, BindingFailedEventArgs e)
    {
        if (sender == app && details.Details is { } shown)
        {
            detailsView?.ShowFailures(FailuresOf(shown));
        }
    }

    /// <summary>The binding failures of a control's own XAML element, as the app last told them: those failed where its
    /// element is written (the editor's line, as its details have it), each saying what it binds, as the Debug console
    /// says a failure it stops on (<see cref="BindingErrors.Stopped"/>); then what the last XAML Hot Reload said in its
    /// start tag's lines.</summary>
    private IReadOnlyList<Words> FailuresOf(ElementDetails? shown)
    {
        if (shown?.Source is not { Line: > 0 } source || app is not LiveApp live)
        {
            return [];
        }
        Func<string, TextSnapshot?> texts = CSharp.ServerPlaces.Texts(parts.Editors);
        List<Words> failed = [.. live.Bindings.Where(failure => failure.Place is { } place && Path.GetFileName(place.File) == Path.GetFileName(source.File)
            && AppPlaces.InEditor(live.Xaml?.InTextNow(place) ?? place, texts) is { } at && at.Line == source.Line && PathNames.Same(at.File, source.File)).Select(BindingErrors.Stopped)];
        if (reloadProblems.Count > 0 && TagLines(source, texts) is (int first, int last))
        {
            failed.AddRange(reloadProblems.Where(p => PathNames.Same(p.Path!, source.File) && p.Position.Line >= first && p.Position.Line <= last)
                .Select(p => LiveTreeWords.XamlHotReloadProblem(p.Severity == Run.ProblemSeverity.Error ? "error" : "warning", p.Worded ?? Words.Verbatim(p.Message))));
        }
        return failed;
    }

    /// <summary>What the last XAML Hot Reload said of the app's XAML, each problem at the editor's line.</summary>
    private IReadOnlyList<Run.Problem> reloadProblems = [];

    /// <summary>What the last Hot Reload came to, which the chosen control shows among its own failures where a problem of
    /// its XAML is in its start tag.</summary>
    public void ShowHotReload(IReadOnlyList<Run.Problem> problems)
    {
        UiThread.Check();
        reloadProblems = [.. problems.Where(p => p.Path is { } path && CSharp.ServerPlaces.CountedAsXml(path))];
        detailsView?.ShowFailures(FailuresOf(details.Details));
    }

    /// <summary>The lines (from zero) a control's element's start tag spans in its file's text as the editor has it.</summary>
    private static (int First, int Last)? TagLines(SourcePlace source, Func<string, TextSnapshot?> texts)
    {
        if (texts(PathNames.Canonical(source.File)) is not { } text || source.Line > text.LineCount)
        {
            return null;
        }
        int offset = Math.Min(text.GetLineStart(source.Line - 1) + Math.Max(0, source.Column - 1), text.Length);
        Passenger.Xaml.Syntax.XmlTree tree = Passenger.Xaml.Syntax.XmlTree.Parse(text.ToString());
        return Passenger.Xaml.XamlFile.ObjectAt(tree, offset) is { } element
            ? (text.GetLineFromOffset(element.Start), text.GetLineFromOffset(Math.Max(element.Start, element.StartTagEnd - 1)))
            : null;
    }

    /// <summary>Select Element shown pressed while the app waits for a control to be pointed at.</summary>
    private void Picking(bool on)
    {
        picking = on;
        if (view is not null)
        {
            view.SelectElement.IsChecked = on;
        }
    }

    /// <summary>The app or game the window follows, or null.</summary>
    public ILiveTreeSource? App => app;

    /// <summary>The control chosen in the tree (by the inspector's id for it), or null.</summary>
    public long? Chosen => chosen;

    /// <summary>Another control was chosen, or none is now.</summary>
    public event EventHandler? ChosenChanged;

    private void Choose(long? id)
    {
        if (chosen != id)
        {
            chosen = id;
            ChosenChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The session debugging the app the window follows, which its property breakpoints are the elements of.</summary>
    private DebugSession? Debugged() => app switch
    {
        LiveApp live => session?.Debug.SessionOf(live),
        Godot.GodotGame game => game.Debugged,
        Unity.UnityPlayMode play => session?.Debug.SessionOfProcess(play.ProcessId),
        _ => null,
    };

    /// <summary>The window follows a session from now: the app of its chosen Debug tab, and whether that app is paused.</summary>
    public void Bind(ProjectSession next)
    {
        UiThread.Check();
        if (session is { } previous)
        {
            previous.LiveAppChanged -= OnSelectedAppChanged;
            previous.Debug.SelectionChanged -= OnSelectedAppChanged;
            previous.Debug.StateChanged -= OnSelectedDebugStateChanged;
        }
        session = next;
        next.LiveAppChanged += OnSelectedAppChanged;
        next.Debug.SelectionChanged += OnSelectedAppChanged;
        next.Debug.StateChanged += OnSelectedDebugStateChanged;
        OnSelectedAppChanged(null, EventArgs.Empty);
    }

    private void OnSelectedAppChanged(object? sender, EventArgs e)
    {
        UiThread.Check();
        if (followedDebugger != session?.Debug)
        {
            if (followedDebugger is not null)
            {
                followedDebugger.Breakpoints.PropertiesChanged -= OnPropertiesChanged;
            }
            followedDebugger = session?.Debug;
            if (followedDebugger is not null)
            {
                followedDebugger.Breakpoints.PropertiesChanged += OnPropertiesChanged;
            }
        }
        Follow(session?.LiveSource);
        if (app is null)
        {
            // An app dotnet watch runs came or went, which the window names without following it.
            ShowState();
        }
        ShowSources();
        OnDebugState();
        OnPropertiesChanged(null, EventArgs.Empty);
    }

    /// <summary>The running games the chooser offers, while no Avalonia or WPF app is followed: each by its configuration's
    /// name, with its process where two share one.</summary>
    private void ShowSources()
    {
        if (view is null)
        {
            return;
        }
        IReadOnlyList<Godot.GodotGame> games = session is { LiveApp: null } current ? current.Games : [];
        string[] names = [.. games.Select(g => games.Count(other => other.Name == g.Name) > 1 && g.ProcessId is int pid ? string.Create(CultureInfo.InvariantCulture, $"{g.Name} ({pid})") : g.Name)];
        view.ShowSources(names, app is Godot.GodotGame game ? games.ToList().IndexOf(game) : -1);
    }

    private void OnSelectedDebugStateChanged(object? sender, EventArgs e) => OnDebugState();

    private void OnPropertiesChanged(object? sender, EventArgs e)
    {
        UiThread.Check();
        ShowWatched();
        IdeErrors.Observe(SyncWatchesAsync());
    }

    /// <summary>Break When Value Changes on a property of the chosen element: a property breakpoint set, or the one there
    /// taken away.</summary>
    private void ToggleBreak(PropertyValue value)
    {
        if (session is not { } current || details.Details is not { } shown || Debugged() is not { } debugged)
        {
            return;
        }
        BreakpointStore store = current.Debug.Breakpoints;
        if (store.FindProperty(debugged, shown.Id, value.Name) is { } existing)
        {
            store.Remove(existing);
            return;
        }
        PropertyBreakpoint added = store.AddProperty(debugged, shown.Id, shown.Name is { Length: > 0 } name ? $"{shown.Type}#{name}" : shown.Type, value.Name);
        parts.Say(LiveTreeWords.BreakSet(added.Location));
    }

    /// <summary>The chosen element's rows marked again when its property breakpoints changed.</summary>
    private void ShowWatched()
    {
        string now = WatchedNow();
        if (now != watchedShown)
        {
            watchedShown = now;
            detailsView?.RefreshProperties();
        }
    }

    private string WatchedNow() => details.Details is { } shown && session is { } current && Debugged() is { } debugged
        ? string.Join(';', current.Debug.Breakpoints.Properties.Where(p => p.Session == debugged && p.Element == shown.Id).Select(p => p.Property).Order(StringComparer.Ordinal))
        : string.Empty;

    /// <summary>The inspectors in the apps told of the property breakpoints as they are now (while each runs): once it ends,
    /// the next input to an app finds the property watched.</summary>
    public Task Watching { get; private set; } = Task.CompletedTask;

    /// <summary>Tells the inspector in each debugged app which of its properties to watch, as the property breakpoints of its
    /// session that are on (none while muted) and their hit counts say; while an app is paused, once it runs. One at a time,
    /// the last word winning.</summary>
    private Task SyncWatchesAsync()
    {
        if (syncing)
        {
            syncAgain = true;
            return Watching;
        }
        Watching = SyncWatchesLoopAsync();
        return Watching;
    }

    private async Task SyncWatchesLoopAsync()
    {
        syncing = true;
        try
        {
            do
            {
                syncAgain = false;
                await SyncWatchesOnceAsync();
            }
            while (syncAgain);
        }
        finally
        {
            syncing = false;
        }
    }

    private async Task SyncWatchesOnceAsync()
    {
        if (session is not { } current)
        {
            return;
        }
        watchesStale = false;
        BreakpointStore store = current.Debug.Breakpoints;
        // Held, so what is done next in the app finds the property watched.
        using IDisposable held = BackgroundWork.Scope();
        foreach ((DebugTab tab, LiveApp live) in current.Debug.Apps.ToList())
        {
            if (live.State != LiveAppState.Connected || tab.Session is not { State: not DebugState.Ended } debugged)
            {
                continue;
            }
            if (debugged.State == DebugState.Paused)
            {
                watchesStale = true;
                continue;
            }
            await SyncWatchesAsync(current, store, debugged, live);
        }
    }

    /// <summary>One app's inspector told of its session's property breakpoints, as <see cref="LiveApp.Watched"/> last said them.</summary>
    private async Task SyncWatchesAsync(ProjectSession current, BreakpointStore store, DebugSession debugged, LiveApp live)
    {
        Dictionary<PropertyBreakpoint, string> wanted = store.Muted ? []
            : store.Properties.Where(p => p.Enabled && p.Session == debugged).ToDictionary(p => p, p => p.HitCondition ?? string.Empty);
        Dictionary<PropertyBreakpoint, string> watched = live.Watched;
        foreach (PropertyBreakpoint gone in watched.Keys.Where(p => !wanted.ContainsKey(p)).ToList())
        {
            if (session != current || current.IsEnded || current.Debug.SessionOf(live) != debugged)
            {
                return;
            }
            watched.Remove(gone);
            try
            {
                await live.UnwatchAsync(gone.Id);
            }
            catch (LiveAppException)
            {
                // An app that cannot answer watches nothing that matters: its debugger has the breakpoint no more.
            }
        }
        foreach ((PropertyBreakpoint breakpoint, string hits) in wanted)
        {
            if (session != current || current.IsEnded || current.Debug.SessionOf(live) != debugged)
            {
                return;
            }
            if (watched.TryGetValue(breakpoint, out string? was) && was == hits)
            {
                continue;
            }
            watched[breakpoint] = hits;
            try
            {
                await live.WatchAsync(breakpoint.Id, breakpoint.Element, breakpoint.Property, breakpoint.HitCondition);
            }
            catch (LiveAppException error)
            {
                if (session == current && !current.IsEnded && current.Debug.SessionOf(live) == debugged)
                {
                    parts.Refuse(LiveTreeWords.BreakFailed(breakpoint.Location, error.Why));
                }
            }
        }
    }

    private bool Paused => Debugged() is { State: DebugState.Paused };

    private void Follow(ILiveTreeSource? next)
    {
        if (app == next)
        {
            return;
        }
        if (app is not null)
        {
            app.StateChanged -= OnAppState;
            app.TreeChanged -= OnTreeChanged;
        }
        if (app is LiveApp left)
        {
            left.Picked -= OnPicked;
            left.BindingFailed -= OnBindingFailed;
        }
        if (app is ILiveGame looped)
        {
            looped.LoopChanged -= OnLoopChanged;
            looped.ElementPicked -= OnGamePicked;
        }
        if (app is IMonitoredGame monitored)
        {
            monitored.MonitorsChanged -= OnMonitors;
            monitored.ShowMonitors(false);
        }
        if (app is Godot.ITunedGame was)
        {
            was.Tuning.Changed -= OnTuning;
            OfferUnkept(was);
            WatchLeft(was);
        }
        app = next;
        pickChosen = false;
        view?.ShowGame(next is ILiveGame, next is ILiveGame { LoopHeld: true }, LoopRuns(next), next is Godot.GodotGame);
        if (detailsView is not null)
        {
            detailsView.PropertiesAlone = next is ILiveScene;
            detailsView.Cells = next is Godot.IGodotValues tuned ? new Godot.GodotValueCells(tuned, this) : null;
        }
        FollowHalf();
        if (next is null && detailsView is not null)
        {
            parts.LetGoOfProperties(detailsView);
        }
        ShowMonitors(MonitorsOf(next as IMonitoredGame));
        FollowCharts();
        Choose(null);
        treeAsks++;
        detailAsks++;
        Picking(false);
        ShowBanner(null);
        ShowTree(null);
        ShowDetails(null, NoneChosen);
        if (next is not null)
        {
            next.StateChanged += OnAppState;
            next.TreeChanged += OnTreeChanged;
        }
        if (next is LiveApp live)
        {
            live.Picked += OnPicked;
            live.BindingFailed += OnBindingFailed;
        }
        if (next is ILiveGame looping)
        {
            looping.LoopChanged += OnLoopChanged;
            looping.ElementPicked += OnGamePicked;
        }
        if (next is IMonitoredGame game)
        {
            game.MonitorsChanged += OnMonitors;
        }
        if (next is Godot.ITunedGame keeping)
        {
            keeping.Tuning.Changed += OnTuning;
        }
        ShowState();
        if (next is { State: LiveAppState.Connected })
        {
            // An app up already (another Debug tab's, chosen again): its tree as it is now, or that it is paused.
            stale = true;
            OnDebugState();
        }
    }

    /// <summary>What the window says of the app: nothing to inspect, waiting for it, why not, gone, or what it runs.</summary>
    private void ShowState()
    {
        switch (app)
        {
            case null when session?.Watched is { } watched:
                ShowStatus(LiveTreeWords.RunsUnderWatch(watched), null, debugs: true);
                break;
            case null:
                ShowStatus(NothingShown, null);
                break;
            case { State: LiveAppState.Waiting }:
                ShowStatus(LiveTreeWords.WaitingForWindows(app.Name), null);
                break;
            case { State: LiveAppState.Refused }:
                ShowMonitors(null);
                ShowStatus(app.Problem, null);
                break;
            case { State: LiveAppState.Ended }:
                ShowTree(null);
                ShowDetails(null, NoneChosen);
                if (detailsView is not null)
                {
                    parts.LetGoOfProperties(detailsView);
                }
                ShowBanner(null);
                ShowMonitors(null);
                Picking(false);
                ShowStatus(LiveTreeWords.Sentence(Ended()), null);
                parts.Dock.Go(window.Id);
                break;
            default:
                ShowStatus(null, Words.Verbatim($"{app.Name} · {app.Framework}"));
                break;
        }
    }

    /// <summary>What the details say while no element is chosen: a scene's are its nodes, chosen in the tree alone.</summary>
    private Words? NoneChosen => app is ILiveScene ? LiveTreeWords.ChooseNode : null;

    /// <summary>What the window says while it follows nothing.</summary>
    public static Words NothingShown => LiveTreeWords.NothingShown;

    /// <summary>Whether the person asked for the game's monitors charted (<see cref="LiveTreeView.ChartsLink"/>).</summary>
    private bool charting;

    /// <summary>The monitors' charts, made as they are first asked for.</summary>
    private Telemetry.MetricsPane? monitorCharts;

    /// <summary>The game's monitors charted while the person asked for them and the window shows them, its connected game's
    /// fed each second its monitors come; else let go, nothing kept. A game's counters read only while they show are read
    /// while the window shows.</summary>
    private void FollowCharts()
    {
        if (app is IMonitoredGame monitored)
        {
            monitored.ShowMonitors(window.IsShown && monitored.State == LiveAppState.Connected);
        }
        if (charting && window.IsShown && app is IMonitoredGame { State: LiveAppState.Connected } game)
        {
            if (monitorCharts?.Feeding != game.Name && game is Godot.GodotGame godot)
            {
                IdeErrors.Observe(godot.NameMonitorsAsync());
            }
            monitorCharts ??= new Telemetry.MetricsPane();
            monitorCharts.ShowFed(game.Name, game.MonitorsCome.Waiting, game.MonitorsCome.Coming);
        }
        else
        {
            monitorCharts?.Stop();
        }
        view?.ShowCharts(charting && app is IMonitoredGame ? monitorCharts : null);
    }

    /// <summary>A game's monitors came, once a second: its status line says them, its charts take them while shown, and
    /// while the window is shown its tree is asked again, so a node the game renames, moves, adds or frees shows without
    /// Refresh; nothing is asked while it is hidden or the game paused.</summary>
    private void OnMonitors(object? sender, EventArgs e)
    {
        if (sender == app && app is IMonitoredGame { State: LiveAppState.Connected } monitored)
        {
            ShowMonitors(MonitorsOf(monitored));
            if (charting && window.IsShown && monitored.MonitorReadings is { Count: > 0 } readings)
            {
                FollowCharts();
                monitorCharts?.Feed(readings);
            }
        }
        if (sender == app && app is Godot.GodotGame { State: LiveAppState.Connected } game)
        {
            ShowSources();
            if (window.IsShown && !Paused && !following)
            {
                IdeErrors.Observe(FollowAsync(game));
            }
            if (window.IsShown && !Paused && !counting && game is { Frame: not null, LoopHeld: false })
            {
                IdeErrors.Observe(CountAsync(game));
            }
        }
    }

    /// <summary>A count of the game's frames asked for by its period is under way.</summary>
    private bool counting;

    /// <summary>The game's frames counted again by its period, once Passenger's helper counts them: the line under the buttons
    /// follows the loop as it runs.</summary>
    private async Task CountAsync(Godot.GodotGame game)
    {
        counting = true;
        try
        {
            await game.TryCountAsync();
        }
        finally
        {
            counting = false;
        }
    }

    /// <summary>A game's line under the buttons: its frames run once counted (held at one while its loop is paused), then its
    /// monitors; null for none.</summary>
    private static Words? MonitorsOf(IMonitoredGame? game)
    {
        if (game is null || (game.MonitorsSaid is null && game.Frame is null))
        {
            return null;
        }
        Words? frame = game.Frame is long count ? LiveTreeWords.Frame(game.LoopHeld ? "true" : "false", count) : game.LoopHeld ? LiveTreeWords.Paused : null;
        return (frame, game.MonitorsSaid) switch
        {
            ({ } at, { } monitors) => LiveTreeWords.FrameAndMonitors(at, monitors),
            ({ } at, null) => at,
            (null, { } monitors) => monitors,
            _ => null,
        };
    }

    /// <summary>The game's loop was held or let go, or its frames counted: its tools and line show it.</summary>
    private void OnLoopChanged(object? sender, EventArgs e)
    {
        if (sender == app && app is ILiveGame game)
        {
            view?.ShowGame(true, game.LoopHeld, LoopRuns(game), game is Godot.GodotGame);
            if (game is IMonitoredGame monitored)
            {
                ShowMonitors(MonitorsOf(monitored));
            }
        }
    }

    /// <summary>Why the game's loop cannot be paused or stepped now: no game followed and no other loop to hold, not up, gone,
    /// paused in the debugger, or held by the Godot editor that plays it.</summary>
    private Words? WhyNotLoop() => app switch
    {
        ILiveGame { EditorHolds: { } held } => held,
        ILiveGame { State: LiveAppState.Waiting } game => LiveTreeWords.NotConnectedYet(game.Name),
        ILiveGame { State: LiveAppState.Ended } game => LiveTreeWords.HasEnded(game.Name),
        ILiveGame game when Paused => LiveTreeWords.PausedInDebugger(game.Name),
        ILiveGame => null,
        _ => Untold is null ? LiveTreeWords.NoGameRunning : null,
    };

    /// <summary>Why Next Frame cannot step a game followed: its loop runs; null for one held, or no game.</summary>
    private static Words? LoopRuns(ILiveTreeSource? followed) => followed is ILiveGame { LoopHeld: false } game ? LiveTreeWords.LoopRuns(game.Name) : null;

    /// <summary>The loop Pause Game Loop holds where no game is followed, or null.</summary>
    private IUntoldLoop? Untold => app is ILiveGame ? null : parts.UntoldLoop?.Invoke();

    /// <summary>Whether the loop Pause Game Loop holds is held: the game's, else the one with no game followed.</summary>
    private bool LoopHeld => app is ILiveGame game ? game.LoopHeld : Untold is { Held: true };

    /// <summary>Pause Game Loop: the game's loop held at its frame, or let go on where it is held, else the loop held where no
    /// game is followed; the status bar (and an agent's ide_action) says the frame it is at where the game says it.</summary>
    private async Task HoldLoopAsync()
    {
        ILiveGame? game = app as ILiveGame;
        IUntoldLoop? untold = game is null ? Untold : null;
        if (WhyNotLoop() is not null || game is null && untold is null)
        {
            return;
        }
        string name = game?.Name ?? untold!.Name;
        bool hold = !LoopHeld;
        using Working? work = parts.Actions.Work.Begin(AppActions.PauseGameLoop, hold ? LiveTreeWords.PausingLoop(name) : LiveTreeWords.ResumingLoop(name), stoppable: false);
        long? frame = null;
        try
        {
            if (game is not null)
            {
                frame = await game.HoldLoopAsync(hold);
            }
            else
            {
                await untold!.HoldAsync(hold);
            }
        }
        catch (LiveAppException failed)
        {
            work?.Tell(false, LiveTreeWords.Titled(ActionTitles.PauseGameLoop, failed.Why));
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.PauseGameLoop, failed.Why));
            return;
        }
        Words said = hold ? frame is long count ? LiveTreeWords.LoopPausedAt(name, count) : LiveTreeWords.LoopPaused(name)
            : frame is long from ? LiveTreeWords.LoopRunsFrom(name, from) : LiveTreeWords.LoopRunsOn(name);
        work?.Tell(true, said);
        parts.Say(said);
    }

    /// <summary>Next Frame: one frame of the game's loop run, the loop held again after it; the status bar (and an agent's
    /// ide_action) says the frame it is at then.</summary>
    private async Task StepAsync()
    {
        if (app is not ILiveGame { LoopHeld: true } game || WhyNotLoop() is not null)
        {
            return;
        }
        using Working? work = parts.Actions.Work.Begin(AppActions.NextFrame, LiveTreeWords.RunningOneFrame(game.Name), stoppable: false);
        try
        {
            long frame = await game.StepAsync();
            Words said = LiveTreeWords.RanOneFrame(game.Name, frame);
            work?.Tell(true, said);
            parts.Say(said);
        }
        catch (LiveAppException failed)
        {
            work?.Tell(false, LiveTreeWords.Titled(ActionTitles.NextFrame, failed.Why));
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.NextFrame, failed.Why));
        }
    }

    /// <summary>A tree asked for by the game's period is under way.</summary>
    private bool following;

    /// <summary>The game's tree asked again by its period: shown only where it differs from the one shown, the node chosen
    /// kept chosen, its details left as they are (a value being typed among them), unless it left the game.</summary>
    private async Task FollowAsync(Godot.GodotGame game)
    {
        following = true;
        // A follow never overtakes a refresh (a pick's, the person's), which shows the chosen node's details with its tree.
        int ask = ++followAsks;
        int refreshed = treeAsks;
        AppTree next;
        try
        {
            next = await game.TreeAsync();
        }
        catch (LiveAppException)
        {
            // The period asks again in a second; Refresh says why.
            return;
        }
        finally
        {
            following = false;
        }
        if (ask != followAsks || refreshed != treeAsks || app != game || (tree is not null && AppQuery.Same(tree.Roots, next.Roots)))
        {
            return;
        }
        ShowTree(next);
        if (chosen is long id && !View.Choose(id))
        {
            Choose(null);
            ShowDetails(null, LiveTreeWords.NodeLeft);
        }
    }

    /// <summary>A property of the chosen element set to what the person typed, its details asked again to show what the
    /// app made of it; the status bar says what came of it.</summary>
    private async Task SetAsync(PropertyValue value, string text)
    {
        if (app is not ILiveTreeValues values || details.Details is not { } shown)
        {
            return;
        }
        string element = shown.Name is { Length: > 0 } name ? $"{shown.Type} {name}" : shown.Type;
        try
        {
            await values.SetAsync(shown.Id, value, text);
        }
        catch (LiveAppException error)
        {
            parts.Refuse(LiveTreeWords.NotSet(element, value.Name, error.Why));
            return;
        }
        parts.Say(LiveTreeWords.SetTo(element, value.Name, text));
        await ShowDetailsAsync(shown.Id);
    }

    /// <summary>Shows the window beside the Game window a game may be drawn in and the Properties window, which stay in view,
    /// and the element chosen in the Properties window.</summary>
    private void ShowWindow()
    {
        parts.Dock.ComeBeside(window.Id, ToolWindowIds.Game, ToolWindowIds.Properties);
        if (app is { State: not LiveAppState.Ended })
        {
            ShowInProperties();
        }
    }

    private void OnAppState(object? sender, EventArgs e)
    {
        if (sender != app)
        {
            return;
        }
        ShowState();
        FollowCharts();
        if (app is Godot.ITunedGame { State: LiveAppState.Ended } ended)
        {
            OfferUnkept(ended);
        }
        if (app!.State == LiveAppState.Ended && session?.LiveSource is { State: not LiveAppState.Ended })
        {
            OnSelectedAppChanged(null, EventArgs.Empty);
            return;
        }
        if (app!.State == LiveAppState.Connected)
        {
            // Run runs what the person wants to use: the window comes by itself for the debugger's alone.
            if (!Undebugged)
            {
                ShowWindow();
            }
            IdeErrors.Observe(RefreshAsync());
            IdeErrors.Observe(SyncWatchesAsync());
        }
    }

    private void OnTreeChanged(object? sender, EventArgs e)
    {
        if (sender != app)
        {
            return;
        }
        // A game's nodes come and go many times a minute, and reading the node chosen runs its script's getters: only its tree is asked.
        if (app is Godot.GodotGame game && window.IsShown && !Paused)
        {
            if (!following)
            {
                IdeErrors.Observe(FollowAsync(game));
            }
            return;
        }
        IdeErrors.Observe(RefreshAsync());
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ToolWindow.IsShown))
        {
            return;
        }
        FollowCharts();
        ShownChanged?.Invoke(this, EventArgs.Empty);
        if (window.IsShown && app is null)
        {
            // dotnet watch may have built, since it was last asked, the app it runs.
            ShowState();
        }
        if (window.IsShown && stale)
        {
            IdeErrors.Observe(RefreshAsync());
        }
        else if (!window.IsShown && WhyNotAsk() is null && app is LiveApp live)
        {
            // Nothing outlined in the app while the window that chose it is away.
            IdeErrors.Observe(Unoutline(live));
        }
        else if (!window.IsShown && WhyNotAsk() is null && app is ILiveGame game && outlined)
        {
            outlined = false;
            IdeErrors.Observe(UnoutlineAsync(game));
        }
    }

    /// <summary>Whether an element of the game followed is outlined in it, the game drawing the outline.</summary>
    private bool outlined;

    private async Task UnoutlineAsync(ILiveGame game)
    {
        try
        {
            await game.OutlineAsync(null, Outline());
        }
        catch (LiveAppException)
        {
            // A game that cannot be told has no outline to take away that matters.
        }
    }

    /// <summary>The colour a game draws its outline of the node chosen in: the window's accent, red, green and blue from 0 to 1.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private (double Red, double Green, double Blue) Outline() =>
        Tokens.Find(parts.Dock, TokenKeys.Accent) is ISolidColorBrush { Color: var accent }
            ? (accent.R / 255.0, accent.G / 255.0, accent.B / 255.0)
            : throw new InvalidOperationException("The theme gives no accent");

    private static async Task Unoutline(LiveApp live)
    {
        try
        {
            await live.HighlightAsync(null);
        }
        catch (LiveAppException)
        {
            // An app that cannot answer has no outline to take away that matters.
        }
    }

    private void OnDebugState()
    {
        if (app is LiveApp { State: LiveAppState.Ended })
        {
            // Its session's end says the app has ended, where its inspector's connection closed while it ran.
            ShowState();
        }
        bool paused = Paused && app is { State: LiveAppState.Connected };
        bool ran = Undebugged && app is { State: LiveAppState.Waiting or LiveAppState.Connected };
        ShowBanner(paused ? LiveTreeWords.AppPaused(app!.Name) : ran ? LiveTreeWords.StartedWithRun(app!.Name) : null, debugs: ran);
        if (!paused && stale)
        {
            IdeErrors.Observe(RefreshAsync());
        }
        // Any app's session may have run on since its watches changed, the one followed or another.
        if (watchesStale)
        {
            IdeErrors.Observe(SyncWatchesAsync());
        }
    }

    /// <summary>What the window says of an app whose inspector has gone: that its connection closed while the session debugging
    /// it runs on, else that the app has ended.</summary>
    private Words Ended() => app is LiveApp && Debugged() is { State: not DebugState.Ended } ? Refusals.InspectorGone(app.Name) : LiveTreeWords.HasEnded(app!.Name);

    /// <summary>Why the window cannot ask the app now: nothing inspected, not up yet, refused, gone, or paused.</summary>
    private Words? WhyNotAsk() => app switch
    {
        null => LiveTreeWords.NothingDebugged,
        { State: LiveAppState.Waiting } => LiveTreeWords.NoWindowsYet(app.Name),
        { State: LiveAppState.Refused } => app.Problem,
        { State: LiveAppState.Ended } => Ended(),
        _ when Paused => LiveTreeWords.IsPaused(app.Name),
        _ => null,
    };

    /// <summary>Asks the app for its tree and shows it, the chosen control's details again with it; marked to ask again
    /// later while the app is paused or the window hidden.</summary>
    public async Task RefreshAsync()
    {
        UiThread.Check();
        if (app is not { State: LiveAppState.Connected } live)
        {
            return;
        }
        if (Paused || !window.IsShown)
        {
            stale = true;
            return;
        }
        stale = false;
        int ask = ++treeAsks;
        using IDisposable held = BackgroundWork.Scope();
        AppTree tree;
        try
        {
            tree = await live.TreeAsync();
        }
        catch (LiveAppException error)
        {
            if (ask == treeAsks && app == live)
            {
                // Asked again once the app runs, should it have paused while asked.
                stale = true;
                ShowStatus(null, error.Why);
            }
            return;
        }
        if (ask != treeAsks || app != live)
        {
            return;
        }
        ShowTree(tree);
        ShowState();
        if (chosen is long id)
        {
            if (View.Choose(id))
            {
                await ShowDetailsAsync(id);
            }
            else
            {
                Choose(null);
                ShowDetails(null, LiveTreeWords.ControlLeft);
            }
        }
    }

    /// <summary>The words of rows come into sight asked of the app, while it runs and the window shows.</summary>
    private async Task TellTextsAsync(LiveTreeView shown, IReadOnlyList<long> elements)
    {
        if (app is not ILiveTexts told)
        {
            // None to tell: a game's nodes say what they are by type and name alone.
            return;
        }
        if (app is not { State: LiveAppState.Connected } live || Paused || !window.IsShown)
        {
            // Read with the tree, asked again once the app runs or the window shows.
            stale |= app is { State: LiveAppState.Connected };
            shown.ShowTexts(elements, null);
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        IReadOnlyDictionary<long, string>? texts = null;
        try
        {
            texts = await told.TextsAsync(elements);
        }
        catch (LiveAppException)
        {
            // The words are a courtesy, as the outline is: the tree says what went wrong, if anything did.
        }
        if (app == live)
        {
            shown.ShowTexts(elements, texts);
        }
    }

    /// <summary>A control the person chose in the tree, or picked in the app with Select Element, has its details shown;
    /// raised on the UI thread.</summary>
    public event EventHandler<ElementDetails>? ElementShown;

    /// <summary>A control chosen in the tree: its details shown, and it outlined in the app.</summary>
    public Task ChooseAsync(long id) => ChooseAsync(id, byPerson: true);

    /// <summary>The control an Avalonia or WPF app made at a place of a XAML file (where its element's name starts, as the
    /// app's build counted, from one) chosen in the tree, its details shown and it outlined in the app, as a person's choice
    /// of its row would, but told to no one; of several made there, the one nearest the control chosen. False when the app
    /// made nothing there, or cannot be asked now.</summary>
    public async Task<bool> ChooseMadeAsync(string file, XamlSpot spot)
    {
        UiThread.Check();
        if (app is not LiveApp { State: LiveAppState.Connected } live || Paused)
        {
            return false;
        }
        XamlValues made;
        try
        {
            made = await live.MadeAsync(new XamlRead(file, [spot], chosen));
        }
        catch (LiveAppException)
        {
            return false;
        }
        if (app != live || made.Elements is not [{ Id: long id }, ..])
        {
            return false;
        }
        if (id != chosen)
        {
            if (view is not null && tree is not null)
            {
                view.Choose(id);
            }
            await ChooseAsync(id, byPerson: false);
        }
        return true;
    }

    private async Task ChooseAsync(long id, bool byPerson)
    {
        UiThread.Check();
        Choose(id);
        await ShowDetailsAsync(id);
        if (chosen == id)
        {
            ShowInProperties();
        }
        if (byPerson && chosen == id && details.Details is { } shown && shown.Id == id)
        {
            ElementShown?.Invoke(this, shown);
        }
        if (app is LiveApp { State: LiveAppState.Connected } live && !Paused)
        {
            try
            {
                await live.HighlightAsync(id);
            }
            catch (LiveAppException)
            {
                // The outline is a courtesy: the details say what went wrong, if anything did.
            }
        }
        // A headless Godot game draws nothing to outline in, where a Unity Editor in batch mode still draws its pictures.
        else if (app is ILiveGame { State: LiveAppState.Connected } game && game is not Godot.GodotGame { Headless: true } && !Paused && window.IsShown)
        {
            try
            {
                outlined = true;
                await game.OutlineAsync(id, Outline());
            }
            catch (LiveAppException)
            {
                // The outline is a courtesy: the details say what went wrong, if anything did.
            }
        }
    }

    private async Task ShowDetailsAsync(long id)
    {
        if (app is not { State: LiveAppState.Connected } live)
        {
            return;
        }
        if (Paused)
        {
            if (details.Details?.Id != id)
            {
                ShowDetails(null, LiveTreeWords.PropertiesWhenRunning(live.Name));
            }
            return;
        }
        int ask = ++detailAsks;
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            ElementDetails details = await live.DetailsAsync(id);
            if (ask == detailAsks && app == live)
            {
                ShowDetails(AppPlaces.InEditor(details, parts.Editors, live as LiveApp), null);
                detailsView?.ShowRead((live as Godot.GodotGame)?.RanByReading(id));
                watchedShown = WatchedNow();
                ShowKeepAll();
            }
        }
        catch (LiveAppException error)
        {
            if (ask == detailAsks && app == live)
            {
                ShowDetails(null, error.Why);
            }
        }
    }

    /// <summary>Why Select Element cannot point at the app's elements: none to ask, a game's editor holding it, or an app whose
    /// inspector picks none (<see cref="LiveApp.WhyNotPicked"/>).</summary>
    private Words? WhyNotPick() => WhyNotAsk() ?? (app as ILiveGame)?.EditorHolds ?? (app as LiveApp)?.WhyNotPicked;

    /// <summary>Select Element on or off in the app; the status bar says what to do, or why it cannot.</summary>
    public async Task PickAsync(bool on)
    {
        UiThread.Check();
        Picking(on);
        if (WhyNotPick() is { } why)
        {
            Picking(false);
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.SelectElement, why));
            return;
        }
        if (app is ILiveGame game)
        {
            await PickInGameAsync(game, on);
            return;
        }
        if (app is not LiveApp live)
        {
            Picking(false);
            return;
        }
        try
        {
            await live.PickAsync(on);
        }
        catch (LiveAppException error)
        {
            Picking(false);
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.SelectElement, error.Why));
            return;
        }
        if (on)
        {
            parts.Say(LiveTreeWords.PointAtControl(live.Name, KeyWords.Of(Avalonia.Input.Key.Escape)));
        }
    }

    /// <summary>Whether Select Element picks the game's 3D nodes: as chosen, else as the game's tree has them.</summary>
    private bool pickIn3D;

    /// <summary>Whether <see cref="pickIn3D"/> was chosen for the game followed, which its tree then no longer chooses.</summary>
    private bool pickChosen;

    /// <summary>Whether a game's tree holds a node of Godot's 3D kinds (a Node3D, a Camera3D), which Select Element then picks
    /// among at first.</summary>
    private static bool Has3D(AppTree shown) => AppQuery.Flatten(shown.Roots).Any(n => n.Element.Type.EndsWith("3D", StringComparison.Ordinal));

    private void ShowPickIn(bool in3D)
    {
        pickIn3D = in3D;
        view?.ShowPickIn(in3D);
    }

    /// <summary>Select Element made to pick among the game's 3D nodes, or its 2D ones; told to the game at once where it picks.</summary>
    private async Task PickInAsync(bool in3D)
    {
        pickChosen = true;
        ShowPickIn(in3D);
        if (picking && app is ILiveGame { State: LiveAppState.Connected } game)
        {
            await PickInGameAsync(game, on: true);
        }
    }

    /// <summary>Select Element on or off in a game: a click in it picks an element (a Godot game's among its 2D or 3D nodes,
    /// as the window's chooser says), which the tree then chooses; the status bar (and an agent's ide_action) says what to do.</summary>
    private async Task PickInGameAsync(ILiveGame game, bool on)
    {
        bool in3D = pickIn3D && game is Godot.GodotGame;
        using Working? work = parts.Actions.Work.Begin(AppActions.SelectElement, on ? LiveTreeWords.TellingToPick(game.Name) : LiveTreeWords.TellingToTakeInput(game.Name), stoppable: false);
        try
        {
            await game.PickAsync(on, in3D, Outline());
        }
        catch (LiveAppException error)
        {
            Picking(false);
            work?.Tell(false, LiveTreeWords.Titled(ActionTitles.SelectElement, error.Why));
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.SelectElement, error.Why));
            return;
        }
        Words said = !on ? LiveTreeWords.SelectElementOff(game.Name) : game.PickHow(in3D);
        work?.Tell(true, said);
        parts.Say(said);
    }

    /// <summary>A click in the game picked an element, or found none: the tree, asked again, chooses the element, its details
    /// and script's link shown; Select Element is off once one is picked.</summary>
    private void OnGamePicked(object? sender, LivePick? picked)
    {
        if (sender != app || app is not ILiveGame game)
        {
            return;
        }
        if (picked is null)
        {
            Words said = game.NothingPicked;
            parts.Say(said);
            IdeErrors.Observe(SayMissedAsync(game, said));
            return;
        }
        Picking(false);
        outlined = true;
        Choose(picked.Id);
        ShowWindow();
        IdeErrors.Observe(RefreshAsync());
    }

    /// <summary>What a pick that found nothing says once the game looked at the point: why, where it can say.</summary>
    private async Task SayMissedAsync(ILiveGame game, Words said)
    {
        if (await game.MissedAsync() is { } missed && app == game)
        {
            parts.Say(LiveTreeWords.Why(said, missed));
        }
    }

    /// <summary>Chooses a control by the inspector's id for it, when the app the window follows is that process: the tree,
    /// asked again, chooses it. False for any other process.</summary>
    public bool Reveal(int processId, long id)
    {
        UiThread.Check();
        if (app is not { State: LiveAppState.Connected, ProcessId: int running } || running != processId)
        {
            return false;
        }
        Choose(id);
        ShowWindow();
        IdeErrors.Observe(RefreshAsync());
        return true;
    }

    /// <summary>The person pointed at a control in the app (or pressed Escape there): the tree, asked again, chooses it.</summary>
    private void OnPicked(object? sender, long? id)
    {
        if (sender != app)
        {
            return;
        }
        Picking(false);
        if (id is long element)
        {
            Choose(element);
            ShowWindow();
            IdeErrors.Observe(PickedAsync(element));
        }
    }

    /// <summary>The tree asked again for the control picked in the app, which is told as the person's choice once its
    /// details are shown.</summary>
    private async Task PickedAsync(long element)
    {
        await RefreshAsync();
        if (chosen == element && details.Details is { } shown && shown.Id == element)
        {
            ElementShown?.Invoke(this, shown);
        }
    }

    private void GoTo(SourcePlace place) => IdeErrors.Observe(GoToAsync(place));

    /// <summary>Opens the XAML a link names: a control's element, a style's selector or a setter, at its line (the details
    /// shown have the editor's, <see cref="AppPlaces"/>); a root recorded by its file alone at its root element. The app
    /// named the file, so the disk is asked of it off the window's thread, and only where it may be (<see cref="FoundPaths"/>).</summary>
    private async Task GoToAsync(SourcePlace place)
    {
        string? path = await FoundPaths.FileAsync(place.File);
        UiThread.Check();
        if (path is null)
        {
            parts.Refuse(LiveTreeWords.NotOnThisMachine(place.File));
            return;
        }
        TextPosition at = place.Line > 0 ? new TextPosition(place.Line - 1, Math.Max(0, place.Column - 1)) : RootElement(CSharp.ServerPlaces.TextOf(parts.Editors, path));
        parts.Navigate(path, at);
    }

    /// <summary>Where a XAML file's root element starts in the editor's lines: its first tag that is no declaration or comment.</summary>
    private static TextPosition RootElement(TextSnapshot? text)
    {
        for (int line = 0; text is not null && line < text.LineCount; line++)
        {
            LineSpan span = text.GetLine(line);
            string shown = text.GetText(span.Start, span.Length);
            int tag = shown.IndexOf('<', StringComparison.Ordinal);
            if (tag >= 0 && !shown.AsSpan(tag).StartsWith("<?") && !shown.AsSpan(tag).StartsWith("<!"))
            {
                return new TextPosition(line, tag + 1);
            }
        }
        return new TextPosition(0, 0);
    }
}
