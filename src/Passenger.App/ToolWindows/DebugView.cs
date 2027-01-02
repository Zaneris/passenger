using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>What a Timeline row stands for: a recorded moment; how many came before or after those read, which choosing
/// it reads; or the live stop, after them all.</summary>
public enum TimelinePlace
{
    Moment,
    Earlier,
    Later,
    Live,
}

/// <summary>A row of the Timeline pane: a recorded moment, under the call it ran in, a call's own moments under it, open
/// until closed; round those read, how many moments came before or after them (<see cref="Count"/>); and last the live stop.</summary>
public sealed class TimelineRow(DapMoment? moment, int depth, TimelinePlace place = TimelinePlace.Moment, int count = 0) : Observable, ITreeRow
{
    private bool expanded = true;

    /// <summary>The moment it is, null for the rows round them.</summary>
    public DapMoment? Moment { get; } = moment;

    public int Depth { get; } = depth;

    public TimelinePlace Place { get; } = place;

    /// <summary>How many moments an earlier or later row stands for.</summary>
    public int Count { get; } = count;

    /// <summary>The call's row it is under, null at the top.</summary>
    internal TimelineRow? Holder { get; set; }

    /// <summary>The frame the live stop's row says the program stopped in.</summary>
    public DapStackFrame? Where { get; init; }

    /// <summary>The moments recorded in its call, in order.</summary>
    internal List<TimelineRow> Below { get; } = [];

    /// <summary>Has its row name its place again, whose code an edit may have moved.</summary>
    internal void PlacesMoved() => Raise(nameof(Moment));

    /// <summary>Whether the filter leaves it: it fits, or a moment under it does.</summary>
    internal bool Fits { get; set; } = true;

    public bool Expands => Below.Count > 0;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }
}

/// <summary>The Debug tool window over its <see cref="DebugModel"/>, built as it is first shown: a toolbar down the left
/// (rerun, resume, pause, stop, detach, then View Breakpoints and Mute Breakpoints), the stepping actions across the top
/// beside the Debugger and Console tabs (the steps through code, then Step Back and Step Forward, Evaluate, and Just My Code
/// apart), and under Debugger, on the left half, the frames of the chosen thread beside the variables of the chosen frame,
/// an expression to evaluate or watch above them, and while a program records its Timeline on the right half. Each program
/// debugged has a tab in the window's header (<see cref="DebugModel.Sessions"/>), whose frames, values, console and
/// toolbar the window shows while it is chosen.</summary>
public sealed partial class DebugView : DockPanel, IOwnKeys
{
    private readonly DebugModel model;
    private readonly ComboBox threads;
    private readonly TreeList frames;
    private readonly VariablesList variables;
    private readonly TextBox evaluate;
    private readonly DockPanel debugger;
    /// <summary>The Debugger, Console and Telemetry tabs, by their words.</summary>
    private readonly ToolTabs.Strip<string> tabs = new();
    internal DebugMemoryView Memory { get; }
    private readonly TelemetryPane telemetry = new() { IsVisible = false };
    private readonly Dictionary<string, Button> tools = [];
    private readonly ToggleButton mute;
    private readonly EmptyState placeholder;
    private readonly Banner offer = new();

    /// <summary>Over the live stop's values: where Step Back goes, where nothing of the person's was recorded lately.</summary>
    private readonly Banner quiet;
    private readonly Button offerLink;
    private readonly DockPanel consolePane;
    private readonly ListBox snapshots;
    private readonly EmptyState noSnapshots;
    private readonly Panel snapshotsPane;
    private readonly TreeList moments;
    private readonly TreeRows<TimelineRow> momentRows = [];
    private readonly TextBox momentsFilter = SearchBox.Finding(ToolWindowWords.FilterMoments);
    private List<TimelineRow> momentsTop = [];

    /// <summary>Each moment's row by its number, those read.</summary>
    private readonly Dictionary<int, TimelineRow> momentsByNumber = [];

    /// <summary>The read the rows were made of.</summary>
    private TimelineResponse? momentsRead;

    /// <summary>The live stop's row, the last, while moments are read.</summary>
    private TimelineRow? liveRow;

    /// <summary>The moment shown as the rows last chose it, the live stop's number (0) for none.</summary>
    private int momentChosen = -1;

    /// <summary>Whether the view is choosing a row itself, as the moment shown changes, so no moment is asked for.</summary>
    private bool choosingMoment;

    /// <summary>The place among the run's moments (from the oldest, 0) to choose once the read an edge's row asked for lands.</summary>
    private int? choiceAfterRead;

    /// <summary>The moment whose neighbours were last asked for, so a step past those read asks once.</summary>
    private int askedAround;

    /// <summary>How many moments the filter leaves of those read.</summary>
    private int momentsFitting;
    private readonly EmptyState noMoments;
    private readonly TextBlock timelineSaid;
    private readonly Border timelineBar;
    private readonly DockPanel timelinePane;
    private readonly PaneSplit framesColumn;
    private readonly ToggleButton justMyCode;
    private readonly ShrinkingRow steps;

    /// <summary>The past banner's link back to the live stop.</summary>
    private readonly Button liveStop;

    /// <summary>Under a recorded moment's banner: its locals were not recorded.</summary>
    private readonly TextBlock unrecorded;
    private bool showingFrames;

    public DebugView(DebugModel model)
    {
        this.model = model;
        // What is typed into the console is the program's input.
        consolePane = new DockPanel { IsVisible = false, Children = { model.Console } };
        // The sessions' tabs are in the window's header, after its title.
        ItemsControl sessions = new()
        {
            ItemsSource = model.Sessions,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsPanel = new FuncTemplate<Panel?>(ToolTabs.Row),
        };
        ReusedRows.Use(sessions, SessionTab);
        HeaderTools = sessions;

        threads = new ToolDropDown(ToolWindowWords.NoPausedThreads)
        {
            [DockProperty] = Dock.Top,
            Margin = new Thickness(Gaps.Small, Gaps.Small, Gaps.Small, Gaps.Tight),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = model.Threads,
        };
        ShownWords.Set(threads, Avalonia.Automation.AutomationProperties.NameProperty, ToolWindowWords.Threads);
        // The thread the program stopped on marked, as the Timeline marks the live stop; the others keep the mark's room.
        ReusedRows.Use(threads, () =>
        {
            RowIcon mark = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Small, 0) };
            TextBlock label = new() { VerticalAlignment = VerticalAlignment.Center };
            ShrinkingRow row = new() { Children = { mark, label } };
            return row.Showing<DapThread>(thread =>
            {
                bool stopped = thread.Id == model.StoppedThread;
                mark.DataKey = stopped ? IconKeys.Pause : null;
                ShownWords.Set(label, TextBlock.TextProperty, ThreadLabel(thread));
                ShownWords.Set(row, Avalonia.Automation.AutomationProperties.NameProperty, stopped ? ToolWindowWords.StoppedThread(ThreadLabel(thread)) : ThreadLabel(thread));
            });
        });
        threads.SelectionChanged += (_, _) =>
        {
            if (!showingFrames && threads.SelectedItem is DapThread thread)
            {
                model.ChooseThread(thread);
            }
        };
        frames = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = model.FrameRows,
        };
        ShownWords.Set(frames, Avalonia.Automation.AutomationProperties.NameProperty, ToolWindowWords.Frames);
        ReusedRows.Use(frames, FrameRowView);
        frames.SelectionChanged += (_, _) =>
        {
            if (!showingFrames && frames.SelectedItem is FrameRow { Frame: { } frame })
            {
                model.ChooseFrame(frame);
            }
        };
        // A click anywhere on a run folded opens or closes it, as its chevron does, which takes its own.
        frames.Tapped += (_, e) =>
        {
            if (e.Source is Visual hit && hit.FindAncestorOfType<RowExpander>(includeSelf: true) is null
                && hit.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is FrameRow { Frame: null } run)
            {
                ToggleFold(run);
            }
        };
        // Right, Left, Enter and a click open or close a run folded; F4 goes to the chosen frame's line, as its menu's Go to Source does.
        TreeKeys.Attach<FrameRow>(frames, ToggleFold, row =>
        {
            if (row.Frame is not { Source: not null } frame)
            {
                return false;
            }
            model.GoToFrame(frame);
            return true;
        });
        DockPanel framesPane = new() { Children = { threads, frames } };

        evaluate = new TextBox
        {
            [DockProperty] = Dock.Top,
            [ShownWords.NameProperty] = ToolWindowWords.EvaluateField,
            Margin = new Thickness(Gaps.Small, Gaps.Small, Gaps.Small, Gaps.Tight),
        };
        Words enter = KeyWords.Of(Key.Enter);
        // Its watch's keys in its tip where the field is too narrow for them, so its words never end before its keys.
        ActionTips.SetWords(evaluate, AppActions.AddToWatches, keys => keys is null ? ToolWindowWords.EvaluateWithKey(enter) : ToolWindowWords.EvaluateOrWatch(enter, keys),
            _ => ToolWindowWords.EvaluateWithKey(enter));
        evaluate.AddHandler(KeyDownEvent, OnEvaluateKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // The debugger the model has now asked, whichever folder's it is: each folder's sets it as it is made.
        variables = new VariablesList(model.Tree) { DataWatch = node => model.DataWatch!(node) };
        variables.EvaluateRequested += (_, request) => model.Evaluate(request.Expression, request.Watch);
        variables.WatchRemoved += (_, watch) => model.Unwatch(watch);
        variables.SetValueRequested += (_, request) => model.SetValue(request.Node, request.Value);
        variables.RunWithThreadsRequested += (_, node) => model.RunWithThreads(node);
        variables.PinRequested += (_, node) => model.Pin(node);
        variables.MarkRequested += (_, node) => model.Mark(node);
        variables.MarksWhyNot = () => model.MarksWhyNot();
        variables.Pinned = node => model.Pinned(node);
        variables.DataBreakpointRequested += (_, node) => model.ToggleDataBreakpoint(node);
        variables.TextOpened += (_, node) => model.OpenText(node);
        variables.Refused += (_, why) => model.Refuse(why);
        Memory = new DebugMemoryView(model);
        variables.MemoryRequested += (_, request) => ShowMemoryAt(request.Address, request.Expression);
        variables.MemoryWhyNot = model.WhyNoMemory;
        variables.ChangeRequested += (_, node) => model.WhenChanged(node.Recorded!);
        variables.ChangeWhyNot = () => model.WhyNotWhenChanged();
        ListMenus.Attach(frames, FramesMenu);
        ListMenus.Attach(threads, ThreadsMenu);
        // Over the values, once every thread ran in an evaluation: those read before it may have moved.
        Banner moved = new();
        moved.Link(ReadAgain, model.ReadAgain);
        moved.Say(model.Moved);
        // Over the live stop's values, on one line so they stay in sight: where Step Back goes, further than it looks.
        quiet = new Banner();
        quiet.Say(QuietSaid());
        // Over the values of a snapshot shown as a past stop: which it is, its values as they were then, as a moment's says.
        Banner past = Banner.Past();
        past.Link(BackToSnapshots, model.ShowSnapshots);
        past.Say(PastSaid());
        // Over the values of a recorded moment shown as a past stop: which it is, the live stop a link away, heard as it changes.
        Banner recalled = Banner.Past(wraps: true);
        // Named with its keys, as a link offering an action is; what it shows in its tip.
        liveStop = recalled.Link(null, model.BackToLive);
        ActionTips.SetWords(liveStop, AppActions.ShowLiveStop, keys => ActionTips.Named(BackToLive, keys));
        ShownWords.Set(liveStop, ToolTip.TipProperty, DebuggingWords.LiveStopAbout);
        recalled.Say(RecalledSaid());
        // Under it, what a moment keeps, one line, its whole words in its tip.
        unrecorded = MutedText.Caption(DebuggingWords.LocalsNotRecorded);
        unrecorded.Margin = new Thickness(Gaps.Normal, Gaps.Small);
        ShownWords.Set(unrecorded, ToolTip.TipProperty, DebuggingWords.LocalsNotRecorded);
        DockPanel.SetDock(unrecorded, Dock.Top);
        unrecorded.IsVisible = model.ShownSnapshot is { Moment: not null, Line: null };
        model.MovedChanged += (_, _) =>
        {
            moved.Say(model.Moved);
            quiet.Say(QuietSaid());
            past.Say(PastSaid());
            string? before = recalled.Said;
            Words? now = RecalledSaid();
            recalled.Say(now);
            if (recalled.Said is { } shown && shown != before)
            {
                Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(now, Urgency.Polite, recalled);
            }
            unrecorded.IsVisible = model.ShownSnapshot is { Moment: not null, Line: null };
            ShowTools();
        };
        DockPanel variablesPane = new() { Children = { evaluate, moved, quiet, past, recalled, unrecorded, variables } };

        // Enter or a double click shows a moment as a past stop, as choosing it does.
        moments = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = momentRows };
        ListFilter.Over(momentsFilter, [calls, moments], () => model.TimelineShows == TimelineShows.Calls ? calls : moments);
        ShownWords.Set(moments, Avalonia.Automation.AutomationProperties.NameProperty, ToolWindowWords.TimelineTab);
        ReusedRows.Use(moments, MomentRow);
        TreeKeys.Attach<TimelineRow>(moments, ToggleMoment, row =>
        {
            Take(row);
            return true;
        });
        moments.SelectionChanged += (_, _) =>
        {
            if (!choosingMoment && moments.SelectedItem is TimelineRow row)
            {
                Take(row);
            }
        };
        ListMenus.Attach(moments, () => moments.SelectedItem is not TimelineRow { Moment: not null } chosen ? [] :
        [
            ListMenus.Open(ShowAsStop, () => Take(chosen)),
            ListMenus.Item(ToolWindowWords.ShowCallsOfMethod, () => model.WantMethodOf(chosen.Moment!)),
        ]);
        noMoments = new EmptyState();
        noMoments.ActionRequested += (_, action) => model.Request(action);
        TypedText.Hear(momentsFilter, () =>
        {
            ShowTimeline();
            FilterCalls();
            ShowTimelineSaid();
        });
        HearCalls();
        // What it lists and how many beside the filter, on one line, so a docked window's rows go to the list.
        timelineSaid = new TextBlock
        {
            Margin = new Thickness(0, 0, Gaps.Normal, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        timelineSaid.Classes.Add(StyleClasses.Caption);
        timelineSaid.Classes.Add(StyleClasses.Muted);
        // Its words whole before the filter grows past its least, the filter kept at the bar's end.
        ToolFlow.SetFills(timelineSaid, new ToolLayout.Fills(0, Own: true));
        timelineBar = ToolBars.Top(ToolBars.Flow(timelineViews, timelineSaid, ToolFlow.Spring(), momentsFilter));
        // Given way to the values, it keeps its bar and cuts what it has no room for, never drawing it over the bar or them.
        timelinePane = new DockPanel { ClipToBounds = true, Children = { timelineBar, overview, trend, new Panel { ClipToBounds = true, Children = { callsTable, moments, noMoments } } } };
        // Where its height changes, or its bar's as the bar's parts wrap, the charts it has room for.
        timelineBar.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged)
            {
                ShowOverview();
            }
        };
        timelinePane.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged || e.WidthChanged)
            {
                ShowOverview();
            }
        };
        model.TimelineChanged += (_, _) =>
        {
            FollowTimeline();
            ChooseShownCall();
            ShowOverview();
            ShowStepsInTime();
        };
        model.TimelineFocused += (_, _) => ListKeys.Hold(model.TimelineShows == TimelineShows.Calls ? calls : moments, chooseFirst: false, NavigationMethod.Tab);

        // The thread and frames nearly half of the stop's panes and the variables and watches the rest, so a narrow window narrows both.
        PaneSplit values = new(framesPane, variablesPane, "5*,1,6*");
        // The stop's own story first, over half the width; while a program records, its Timeline beside it (LaysTimeline).
        framesColumn = new PaneSplit(values, timelinePane, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"5*,{TimelineDivider},4*"),
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"*,{TimelineDivider},*"));
        LaysTimeline();
        placeholder = new EmptyState(Refusals.NothingDebugged);
        placeholder.Offer(AppActions.Debug, ActionTitles.Debug);
        placeholder.ActionRequested += (_, action) => model.Request(action);
        // Over the frames and values, what the chosen program's console offers: a terminal, for one stopped needing it.
        offerLink = offer.Link(null, () => model.Console.TakeOffer());
        // Over them too, while the debugger works to show a stop (a library decompiled).
        Banner busy = Banner.Wrapping();
        busy.Say(model.EngineWork);
        model.EngineWorkChanged += (_, _) => busy.Say(model.EngineWork);
        debugger = new DockPanel { Children = { offer, busy, new Panel { Children = { framesColumn, placeholder } } } };
        debugger.SizeChanged += (_, _) => LaysTimeline();
        // The room it shares out comes as the frames and values first show (the first stop), or the banners over them go.
        framesColumn.SizeChanged += (_, _) => LaysTimeline();

        // The folder's snapshots, the newest first: Enter or a double click shows one as a past stop.
        snapshots = new ListBox { Classes = { StyleClasses.Tree }, ItemsSource = model.Snapshots };
        ShownWords.Set(snapshots, Avalonia.Automation.AutomationProperties.NameProperty, ToolWindowWords.SnapshotsTab);
        ReusedRows.Use(snapshots, SnapshotRow);
        ListKeys.Act(snapshots, new ListActs
        {
            Open = () =>
            {
                if (snapshots.SelectedItem is TakenSnapshot chosen)
                {
                    model.Choose(chosen);
                }
            },
        });
        ListMenus.Attach(snapshots, () => snapshots.SelectedItem is not TakenSnapshot chosen ? [] :
        [
            ListMenus.Open(ShowAsStop, () => model.Choose(chosen)),
            ListMenus.Item(ToolWindowWords.CopyStack, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, model.StackCopied(chosen.Frames)))),
        ]);
        noSnapshots = new EmptyState(Refusals.NoSnapshots);
        noSnapshots.Offer(AppActions.ToggleSnapshotPoint, ActionTitles.ToggleSnapshotPoint);
        noSnapshots.ActionRequested += (_, action) => model.Request(action);
        snapshotsPane = new Panel { IsVisible = false, Children = { snapshots, noSnapshots } };
        model.Snapshots.CollectionChanged += (_, _) => noSnapshots.IsVisible = model.Snapshots.Count == 0;

        model.ToolsChanged += (_, _) => ShowWhyNoMoments();
        model.HasKeys = () => IsKeyboardFocusWithin;

        tabs.Add(DebuggerTab, ToolWindowWords.DebuggerTab);
        tabs.Add(ConsoleTab, ToolWindowWords.ConsoleTab);
        tabs.Add(MemoryTab, ToolWindowWords.MemoryTab, name: "debugMemoryTab");
        tabs.Add(RunWindows.TelemetryTab, RunWindows.TitleOf(RunWindows.TelemetryTab), name: "debugTelemetryTab").IsVisible = false;
        tabs.Add(SnapshotsTab, ToolWindowWords.SnapshotsTab, name: "debugSnapshotsTab");
        tabs.Choice = DebuggerTab;
        tabs.Chosen += (_, tab) =>
        {
            if (tab == RunWindows.TelemetryTab)
            {
                model.ShowTelemetry();
            }
            else if (tab == SnapshotsTab)
            {
                model.ShowSnapshots();
            }
            else if (tab == MemoryTab)
            {
                model.ShowMemory();
            }
            else
            {
                model.ShowTab(console: tab == ConsoleTab);
            }
            model.ChosePage();
        };
        // Pressed while steps and stops keep to the user's own code, the setting's.
        justMyCode = ToolButtons.Toggle(IconKeys.Filter, ActionTitles.JustMyCode);
        ActionTips.Set(justMyCode, AppActions.JustMyCode, ActionTitles.JustMyCode);
        justMyCode.Click += (_, _) =>
        {
            model.Request(AppActions.JustMyCode);
            justMyCode.IsChecked = model.ShowsJustMyCode;
        };

        // Beside the tabs on one line: the steps through code, then through time, Evaluate, Just My Code apart at the end.
        Button more = null!;
        more = ToolButtons.Of(IconKeys.More, ToolWindowWords.More,
            () => ToolColumn.ShowMore(more, Steps.GoneWhole.OfType<Button>().Where(tool => tool.IsVisible), PlacementMode.BottomEdgeAlignedRight));
        steps = new ShrinkingRow
        {
            Spacing = Gaps.Hair,
            Lister = more,
            Children =
            {
                new Border { Width = 12 },
                Tool(AppActions.StepOver, IconKeys.StepOver, ActionTitles.StepOver),
                Tool(AppActions.StepInto, IconKeys.StepInto, ActionTitles.StepInto),
                Tool(AppActions.SmartStepInto, IconKeys.SmartStepInto, ActionTitles.SmartStepInto),
                Tool(AppActions.StepOut, IconKeys.StepOut, ActionTitles.StepOut),
                Tool(AppActions.RunToCursor, IconKeys.RunToCursor, ActionTitles.RunToCursor),
                ToolBars.Rule(),
            },
        };
        foreach ((string action, string icon, Words title) in DebugModel.StepsInTime)
        {
            steps.Children.Add(Tool(action, icon, title));
            // What it says is asked again once shown.
            tools[action].AttachedToVisualTree += (_, _) => ShowStepsInTime();
        }
        steps.Children.AddRange(
            [
                ToolBars.Rule(),
                Tool(AppActions.Evaluate, IconKeys.Evaluate, ActionTitles.Evaluate.TrimmedEnd('…')),
                new Border { Width = 12 },
                justMyCode,
                model.Overlays,
                model.GameAudio,
            ]);
        // Short of room, all after Step Over give way from the end back to More before the row goes under the tabs.
        foreach (Control going in steps.Children.Skip(2))
        {
            ShrinkingRow.SetGoesWhole(going, true);
        }
        ToolFlow.SetFills(steps, new ToolLayout.Fills(0));
        ToolFlow top = new() { Margin = new Thickness(Gaps.Small, Gaps.Hair), Spacing = Gaps.Hair, Children = { tabs, steps } };
        Border topBar = ToolBars.Top(top);

        // Under the program's own buttons: pressed while every breakpoint is muted.
        mute = ToolButtons.Toggle(IconKeys.MuteBreakpoints, ActionTitles.MuteBreakpoints);
        ActionTips.Set(mute, AppActions.MuteBreakpoints, ActionTitles.MuteBreakpoints);
        mute.Click += (_, _) =>
        {
            model.Request(AppActions.MuteBreakpoints);
            mute.IsChecked = model.ShowsMuted;
        };

        Border leftBar = ToolBars.Side(
            Tool(ProgramButton.Rerun(AppActions.DebugWindowRerun, null)),
            Tool(ProgramButton.Resume(null)),
            Tool(ProgramButton.Pause(null)),
            Tool(ProgramButton.Stop(AppActions.DebugWindowStop, null)),
            Tool(AppActions.Detach, IconKeys.Detach, ActionTitles.Detach),
            HotReloadTool(),
            ToolBars.Gap(),
            Tool(AppActions.ViewBreakpoints, IconKeys.Breakpoints, ActionTitles.ViewBreakpoints.TrimmedEnd('…')),
            mute);

        // Their tips say why they're greyed again once shown, as a tip naming keys is said again then.
        foreach (string action in StopActions)
        {
            tools[action].AttachedToVisualTree += (_, _) => ShowStops();
        }

        Children.Add(leftBar);
        Children.Add(topBar);
        Children.Add(new Panel { Children = { debugger, consolePane, Memory, telemetry, snapshotsPane } });
        model.ToolsChanged += (_, _) => ShowTools();
        model.FramesShown += (_, _) =>
        {
            ShowChosen();
            // Another thread chosen changes whether Step Back goes anywhere.
            ShowStepsInTime();
        };
        model.TabShown += (_, _) => ShowTab();
        AttachedToVisualTree += (_, _) => model.SeenInWindow(true);
        DetachedFromVisualTree += (_, _) => model.SeenInWindow(false);
        model.OfferChanged += (_, _) => ShowOffer();
        model.EvaluateFocused += (_, _) => FocusEvaluate();
        model.PlacesMoved += (_, _) => ShowPlacesAgain();
        ShowTools();
        ShowChosen();
        ShowTab();
        // What the stop's Timeline read before this was made.
        FollowTimeline();
        ShowCalls();
        if (model.EvaluateText is { } text)
        {
            evaluate.Text = text;
        }
    }

    /// <summary>The link over Variables that reads the frame's values anew once every thread ran in an evaluation.</summary>
    public static Words ReadAgain => ToolWindowWords.ReadAgain;

    /// <summary>The link over a snapshot's values back to the list of snapshots.</summary>
    public static Words BackToSnapshots => ToolWindowWords.AllSnapshots;

    /// <summary>The link over a recorded moment's values back to the live stop.</summary>
    public static Words BackToLive => ActionTitles.ShowLiveStop;

    /// <summary>The Timeline pane's list, oldest first, the live stop last.</summary>
    public TreeList MomentsList => moments;

    /// <summary>The Timeline pane's filter's words.</summary>
    public string MomentsFilter
    {
        get => momentsFilter.Text ?? string.Empty;
        set => momentsFilter.Text = value;
    }

    /// <summary>What the Timeline pane says over its moments.</summary>
    public string? TimelineWords => timelineSaid.IsVisible ? timelineSaid.Text : null;

    /// <summary>What the banner over the live stop's values says of where Step Back goes, null while it says nothing.</summary>
    public string? QuietWords => quiet.Said;

    /// <summary>The tools beside the tabs at the window's top, those with no room gone whole.</summary>
    public ShrinkingRow Steps => steps;

    /// <summary>Whether the Debugger tab shows its Timeline pane.</summary>
    public bool ShowsTimeline => timelinePane.IsEffectivelyVisible;

    /// <summary>A snapshot's menu item that shows it as a past stop, as Enter does.</summary>
    public static Words ShowAsStop => ToolWindowWords.ShowFramesAndValues;

    private const string DebuggerTab = "Debugger";

    private const string ConsoleTab = "Console";
    private const string MemoryTab = "Memory";

    /// <summary>The tab of the folder's snapshots.</summary>
    public const string SnapshotsTab = "Snapshots";

    /// <summary>The Snapshots tab's list, newest first.</summary>
    public ListBox SnapshotsList => snapshots;

    /// <summary>What Variables says over a snapshot's values shown as a past stop, null while it shows none.</summary>
    private Words? PastSaid() => model.ShownSnapshot is { Moment: null } shown ? shown.Taken.Cut is { } cut ? Debugging.DebuggingWords.SaidAndCut(shown.Said, cut.Said) : shown.Said : null;

    /// <summary>What Variables says over the live stop's values of where Step Back goes (<see cref="DebugModel.Quiet"/>), null
    /// while a past stop is shown.</summary>
    private Words? QuietSaid() => model.ShownSnapshot is null ? model.Quiet : null;

    /// <summary>What Variables says over a recorded moment's values shown as a past stop, null while it shows none.</summary>
    private Words? RecalledSaid() => model.ShownSnapshot is { Moment: not null } shown ? shown.Taken.Cut is { } cut ? Debugging.DebuggingWords.SaidAndCut(shown.Said, cut.Said) : shown.Said : null;

    /// <summary>A Timeline row: a call's chevron, its kind's mark (a call, a return, an exception thrown or caught in the
    /// error's colour, a breakpoint passed), what happened, indented by the recorded calls it ran in, then where and how long
    /// before the stop, muted; the rows round them say how many moments they stand for, the live stop where it stands.</summary>
    private Control MomentRow()
    {
        RowExpander chevron = RowExpander.Of<TimelineRow>(ToggleMoment);
        RowIcon mark = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock said = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock where = ListRow.BesideText();
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { chevron, mark, said, where } };
        return row.Showing<TimelineRow>(shown =>
        {
            row.Margin = ListRow.Indent(shown.Depth);
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            (mark.DataKey, mark.ForegroundKey) = MarkOf(shown);
            mark.IsVisible = mark.DataKey is not null;
            said.Classes.Set(StyleClasses.Muted, shown.Place is TimelinePlace.Earlier or TimelinePlace.Later);
            ShownWords.Set(said, TextBlock.TextProperty, shown.Place switch
            {
                TimelinePlace.Earlier => ToolWindowWords.EarlierMoments(shown.Count),
                TimelinePlace.Later => ToolWindowWords.LaterMoments(shown.Count),
                TimelinePlace.Live => ToolWindowWords.LiveStopRow,
                _ => shown.Moment!.Said.Said,
            });
            ShownWords.Set(where, TextBlock.TextProperty, shown.Moment is { } moment ? ToolWindowWords.MomentWhere(model.PlaceOrName(Standing(moment)), BeforeStop(moment))
                : shown.Where is { } live ? model.PlaceOrName(live) : null);
        });
    }

    /// <summary>A row's mark, its icon and colour by the theme's keys: none for the rows round the moments.</summary>
    private static (string? Icon, string? Colour) MarkOf(TimelineRow row) => row.Place switch
    {
        TimelinePlace.Live => (IconKeys.Pause, TokenKeys.Icon),
        TimelinePlace.Moment => KindMark(row.Moment!.Kind),
        _ => (null, null),
    };

    /// <summary>A moment's kind's mark, its icon and colour by the theme's keys, as its row and the overview's lane show it:
    /// an exception thrown or caught in the error's colour, a call, a return and a breakpoint passed in the icons'.</summary>
    public static (string Icon, string Colour) KindMark(string kind) => kind switch
    {
        DapMomentKinds.Call => (IconKeys.StepInto, TokenKeys.Icon),
        DapMomentKinds.Return => (IconKeys.StepOut, TokenKeys.Icon),
        DapMomentKinds.Thrown => (IconKeys.Error, TokenKeys.Error),
        DapMomentKinds.Caught => (IconKeys.Problems, TokenKeys.Error),
        _ => (IconKeys.Breakpoints, TokenKeys.Icon),
    };

    /// <summary>How long before the stop a moment was recorded, the program's own time, as its row says it ("−600 ms").</summary>
    private Words BeforeStop(DapMoment moment) =>
        model.TimelineRead?.Stopped is double stopped ? ToolWindowWords.BeforeTheStop(Core.Durations.Words(moment.Before(stopped))) : Words.Verbatim(string.Empty);

    /// <summary>The rows follow what is read and the moment shown: made again only for a new read, the moment shown chosen in
    /// them, those round it asked for where a step went past those read.</summary>
    private void FollowTimeline()
    {
        if (!ReferenceEquals(momentsRead, model.TimelineRead))
        {
            ShowTimeline();
            return;
        }
        ShowLivePlace();
        ChooseShown();
    }

    /// <summary>The timeline as last read, as the filter leaves it (all of it read for the filter first), saying over it how
    /// many led to the stop and how many the filter shows, the moment shown chosen in it.</summary>
    private void ShowTimeline()
    {
        TypedWords words = TypedWords.Of(MomentsFilter);
        TimelineResponse? read = model.TimelineRead;
        if (!words.IsEmpty && read is not null && (read.First > 0 || read.Moments.Count < read.Total))
        {
            // The filter weighs every moment the run keeps.
            model.Want(new TimelineArguments());
        }
        if (!ReferenceEquals(momentsRead, read))
        {
            momentsRead = read;
            momentsTop = Rows(read);
            momentChosen = -1;
        }
        int fitting = 0;
        // Those under a row are weighed before it, so it fits where one of them does.
        foreach (TimelineRow row in Trees.DepthFirst(momentsTop, held => held.Below).Reverse())
        {
            row.Fits = row.Place switch
            {
                TimelinePlace.Moment => row.Below.Any(below => below.Fits) || Fits(row.Moment!, words),
                TimelinePlace.Live => true,
                _ => words.IsEmpty,
            };
            fitting += row.Fits && row.Moment is not null ? 1 : 0;
        }
        momentRows.Show([.. TreeRows<TimelineRow>.Shown(momentsTop.Where(row => row.Fits), row => row.Below.Where(below => below.Fits))]);
        moments.Retell();
        momentsFitting = fitting;
        ShowTimelineSaid();
        ShowWhyNoMoments();
        if (choiceAfterRead is int place && read is not null && place >= read.First && place < read.First + read.Moments.Count)
        {
            // An edge's row asked for what lies past it: the moment beside it, as Up or Down would have gone.
            choiceAfterRead = null;
            Take(momentsByNumber[read.Moments[place - read.First].Index]);
        }
        ChooseShown();
    }

    /// <summary>What the Timeline says beside its filter: how many moments led to the stop, or how many calls of its method
    /// the run recorded, and how many the filter leaves, its whole words in its tip.</summary>
    private void ShowTimelineSaid()
    {
        bool filtered = !TypedWords.Of(MomentsFilter).IsEmpty;
        TimelineResponse? read = model.TimelineRead;
        Words? said = model.TimelineShows == TimelineShows.Calls
            ? model.CallsRead is { Method: { } method } calls
                ? filtered ? ToolWindowWords.CallsFiltered(ToolWindowWords.CallsSaid(calls.Total, method.Said), callsFitting, calls.Total)
                : ToolWindowWords.CallsSaid(calls.Total, method.Said)
                : null
            : model.TimelineSaid is { } all && filtered ? ToolWindowWords.TimelineFiltered(all, momentsFitting, read?.Total ?? 0) : model.TimelineSaid;
        if (said is not null && model.TimelineShows == TimelineShows.Calls && model.Plotted is not null)
        {
            said = ToolWindowWords.Plotting(said, PlottedName());
        }
        ShownWords.Set(timelineSaid, TextBlock.TextProperty, said);
        ShownWords.Set(timelineSaid, ToolTip.TipProperty, said);
        timelineSaid.IsVisible = said is not null;
    }

    /// <summary>Why the Timeline lists no moment, or no call of its method, where it lists none: Restart to Record offered where
    /// the run started recording nothing, Debug where nothing is debugged.</summary>
    private void ShowWhyNoMoments()
    {
        bool listsCalls = model.TimelineShows == TimelineShows.Calls;
        noMoments.IsVisible = listsCalls ? callsFitting == 0 : momentsFitting == 0;
        if (noMoments.IsVisible)
        {
            Words why = listsCalls && model.Moments.Count > 0
                ? model.Subject is not { } subject ? ToolWindowWords.NoMethodChosen
                : model.CallsRead is null ? ToolWindowWords.ReadingCalls
                : model.CallsRead.Total > 0 ? ToolWindowWords.NoCallFits
                : ToolWindowWords.NoCallsOf(subject.Said)
                : model.Moments.Count > 0 ? ToolWindowWords.NoMomentFits : model.TimelineEmpty();
            noMoments.Say(why);
            if (why == Refusals.StartedUnrecorded || why == Refusals.StartedUnrecordedAsked)
            {
                noMoments.Offer(AppActions.RestartToRecord, ActionTitles.RestartToRecord);
            }
            else
            {
                noMoments.Offer(model.NotLive() is null ? null : AppActions.Debug, ActionTitles.Debug);
            }
        }
    }

    /// <summary>The moment shown chosen among the rows as it changes (the live stop's row for none), its call opened, the
    /// person's own choice left as it is otherwise; one a step went to past those read asks for those round it.</summary>
    private void ChooseShown()
    {
        int shown = model.MomentShown?.Index ?? 0;
        if (shown == momentChosen && moments.SelectedItem is not null)
        {
            return;
        }
        TimelineRow? row = model.MomentShown is { } moment ? momentsByNumber.GetValueOrDefault(moment.Index) : liveRow;
        if (row is null)
        {
            if (model.MomentShown is { } past && momentsRead is not null && askedAround != past.Index && MomentsFilter.Length == 0)
            {
                askedAround = past.Index;
                model.Want(new TimelineArguments(Count: DebugModel.MomentsRead, Around: past.Index));
            }
            return;
        }
        momentChosen = shown;
        askedAround = 0;
        for (TimelineRow? holder = row.Holder; holder is not null; holder = holder.Holder)
        {
            if (!holder.IsExpanded)
            {
                ToggleMoment(holder);
            }
        }
        if (!momentRows.Contains(row))
        {
            return;
        }
        choosingMoment = true;
        try
        {
            moments.SelectedItem = row;
        }
        finally
        {
            choosingMoment = false;
        }
        moments.ScrollIntoView(row);
    }

    /// <summary>A row chosen by the person: its moment shown, the live stop's back to it, an edge's the moments past it read.</summary>
    private void Take(TimelineRow row)
    {
        TimelineResponse? read = momentsRead;
        switch (row.Place)
        {
            case TimelinePlace.Moment when model.MomentShown?.Index != row.Moment!.Index:
                model.Choose(row.Moment);
                break;
            case TimelinePlace.Live when model.MomentShown is not null:
                model.BackToLive();
                break;
            case TimelinePlace.Earlier when read is not null:
                choiceAfterRead = read.First - 1;
                int from = Math.Max(0, read.First - DebugModel.MomentsRead);
                model.Want(new TimelineArguments(Count: read.First + read.Moments.Count - from, From: from));
                break;
            case TimelinePlace.Later when read is not null:
                choiceAfterRead = read.First + read.Moments.Count;
                model.Want(new TimelineArguments(Count: read.Moments.Count + DebugModel.MomentsRead, From: read.First));
                break;
        }
    }

    /// <summary>Moments read as rows, each under the recorded call it ran in: those after a call deeper than it, until one as
    /// shallow (its return, or the next call beside it), indented by how deep it ran among those read; how many came before
    /// and after them round them, and the live stop last.</summary>
    private List<TimelineRow> Rows(TimelineResponse? read)
    {
        momentsByNumber.Clear();
        liveRow = null;
        List<TimelineRow> top = [];
        if (read is null || read.Moments.Count == 0)
        {
            return top;
        }
        if (read.First > 0)
        {
            top.Add(new TimelineRow(null, 0, TimelinePlace.Earlier, read.First));
        }
        int shallowest = read.Moments.Min(moment => moment.Depth);
        Stack<TimelineRow> calls = new();
        foreach (DapMoment moment in read.Moments)
        {
            while (calls.TryPeek(out TimelineRow? call) && call.Moment!.Depth >= moment.Depth)
            {
                calls.Pop();
            }
            TimelineRow row = new(moment, moment.Depth - shallowest);
            row.Holder = calls.TryPeek(out TimelineRow? holder) ? holder : null;
            (row.Holder?.Below ?? top).Add(row);
            momentsByNumber[moment.Index] = row;
            if (moment.Kind == DapMomentKinds.Call)
            {
                calls.Push(row);
            }
        }
        if (read.Total - read.First - read.Moments.Count is int later and > 0)
        {
            top.Add(new TimelineRow(null, 0, TimelinePlace.Later, later));
        }
        top.Add(liveRow = new TimelineRow(null, 0, TimelinePlace.Live) { Where = model.LiveTop });
        return top;
    }

    /// <summary>The live stop's row saying where the program stopped, once that is read after its moments.</summary>
    private void ShowLivePlace()
    {
        if (liveRow is not { } old || old.Where == model.LiveTop)
        {
            return;
        }
        liveRow = new TimelineRow(null, 0, TimelinePlace.Live) { Where = model.LiveTop };
        momentsTop[^1] = liveRow;
        if (momentRows.IndexOf(old) is int at and >= 0)
        {
            bool chosen = moments.SelectedItem == old;
            choosingMoment = true;
            try
            {
                momentRows[at] = liveRow;
                if (chosen)
                {
                    moments.SelectedItem = liveRow;
                }
            }
            finally
            {
                choosingMoment = false;
            }
        }
    }

    /// <summary>Whether a moment's words or place hold each word of the filter's.</summary>
    private bool Fits(DapMoment moment, TypedWords words) => words.IsEmpty || words.Fit(moment.Said.Said.Shown, model.PlaceOrName(Standing(moment)).Shown);

    /// <summary>Where a moment read stands to be told (<see cref="MomentSteps.Standing"/>): a loop's turn at the line calling it.</summary>
    private DapStackFrame Standing(DapMoment moment) =>
        momentsRead is { } read && Sorted.FirstAtOrAfter(read.Moments.Count, read.Moments, static (moments, at) => moments[at].Index, moment.Index) is int at
            && at < read.Moments.Count && read.Moments[at].Index == moment.Index ? MomentSteps.Standing(read.Moments, at) : moment.Place;

    /// <summary>Opens a call's row or closes it, as its chevron and Right and Left do.</summary>
    private void ToggleMoment(TimelineRow row)
    {
        row.IsExpanded = !row.IsExpanded;
        momentRows.Follow(row, () => TreeRows<TimelineRow>.Shown(row.Below.Where(below => below.Fits), below => below.Below.Where(under => under.Fits)));
        choosingMoment = true;
        try
        {
            moments.SelectedItem = row;
        }
        finally
        {
            choosingMoment = false;
        }
        moments.Retell();
    }

    /// <summary>A snapshot's row: its number and point, what its point reads at each (its Also read, "total: 6", a failed read
    /// in the error colour), then when, on which thread and how long the program was held, muted; so a snapshot point reads
    /// as a log, none opened.</summary>
    private Control SnapshotRow()
    {
        TextBlock point = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock read = new() { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center };
        TextBlock when = ListRow.BesideText();
        ShrinkingRow row = new() { Height = ListRow.Height, Spacing = Gaps.Normal, Children = { point, read, when } };
        return row.Showing<TakenSnapshot>(snapshot =>
        {
            ShownWords.Set(point, TextBlock.TextProperty, ToolWindowWords.SnapshotNamed(number: Core.Numbers.Words(snapshot.Number), point: snapshot.Point));
            read.Inlines!.Clear();
            foreach ((string said, bool failed) in snapshot.Reads)
            {
                if (read.Inlines.Count > 0)
                {
                    read.Inlines.Add(new Avalonia.Controls.Documents.Run(" · "));
                }
                Avalonia.Controls.Documents.Run value = new(said);
                if (failed)
                {
                    value.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, value.GetResourceObservable(TokenKeys.Error));
                }
                read.Inlines.Add(value);
            }
            read.IsVisible = read.Inlines.Count > 0;
            ShownWords.Set(when, TextBlock.TextProperty, ToolWindowWords.SnapshotTaken(snapshot.Time, snapshot.Program, snapshot.ThreadName, Core.Durations.Words(snapshot.Paused)));
        });
    }

    /// <summary>The window header's own tools: the sessions' tabs.</summary>
    public Control HeaderTools { get; }

    /// <summary>Starts typing over the selected row's value, as F2 does (Set Value).</summary>
    public bool EditSelectedValue() => variables.EditSelectedValue();

    /// <summary>The Variables view's list, whose rows are <see cref="DebugModel.Tree"/>'s.</summary>
    public VariablesList VariablesList => variables;

    /// <summary>A session's tab for whichever session the strip hands it: its name, muted once the session has ended, where
    /// its program stands after it (starting, running, paused, ended), as the Run window's parts say theirs, and its ×,
    /// which closes the session it shows.</summary>
    private Control SessionTab()
    {
        TextBlock name = new();
        TextBlock state = new();
        // Its page failed, its error in a console nobody has seen since.
        RowIcon failed = new() { DataKey = IconKeys.Error, ForegroundKey = TokenKeys.Error, VerticalAlignment = VerticalAlignment.Center };
        ShrinkingRow title = ToolTabs.Stated(name, state);
        title.Children.Insert(0, failed);
        ToggleButton button = null!;
        button = ToolTabs.Tab(title, () =>
        {
            if (button.DataContext is DebugTab shown)
            {
                model.Close(shown);
            }
        }, ToolWindowWords.CloseSession);
        button.Click += (_, _) =>
        {
            if (button.DataContext is DebugTab shown)
            {
                model.Choose(shown);
            }
        };
        return button.Showing<DebugTab>(tab =>
        {
            name.Text = tab.Name;
            name.Classes.Set(StyleClasses.Muted, tab.HasEnded);
            ShownWords.Set(state, TextBlock.TextProperty, tab.State switch
            {
                DebugState.Starting => ToolWindowWords.PartStarting,
                DebugState.Running => ToolWindowWords.PartRunning,
                DebugState.Paused => ToolWindowWords.PartPaused,
                _ => ToolWindowWords.PartEnded,
            });
            failed.IsVisible = tab.HasUnseenFailure;
            ShownWords.Set(button, Avalonia.Automation.AutomationProperties.HelpTextProperty, tab.HasUnseenFailure ? DebuggingWords.PageFailed : null);
            button.IsChecked = tab.IsChosen;
        });
    }

    /// <summary>The thread and frame the model chose, without raising the choice back.</summary>
    private void ShowChosen()
    {
        showingFrames = true;
        try
        {
            threads.SelectedItem = model.SelectedThread;
            frames.SelectedItem = model.RowOf(model.SelectedFrame);
        }
        finally
        {
            showingFrames = false;
        }
    }

    /// <summary>How wide the Debugger tab is at least where its Timeline stands beside the frames and values.</summary>
    private const double TimelineBeside = 900;

    /// <summary>The width from which the Timeline stands beside the values in a tab too short for its rows under them.</summary>
    private const double TimelineBesideShort = 760;

    /// <summary>The Timeline beside the frames and values where the tab is wide, or fairly narrow but too short for a row
    /// under them (a 1000 by 700 window's); under them where it is narrow, as its columns need the width, giving way down to
    /// its bar to the room a stop's values need (<see cref="ValuesKept"/>), and its bar too where that leaves them fewer than
    /// <see cref="ValuesLeast"/> rows unless it was asked for, until the person moves the divider; none where the program
    /// neither records nor recorded.</summary>
    private void LaysTimeline()
    {
        // Each by its least as its style sets it, never as a short row last laid it out.
        double bar = timelineBar.MinHeight;
        double field = evaluate.MinHeight + evaluate.Margin.Top + evaluate.Margin.Bottom;
        double stop = field + ValuesKept * ListRow.Height;
        double room = framesColumn.Bounds.Height - TimelineDivider;
        // Under the values where the tab is narrow, but beside them where under them it would have room for no row.
        double wide = debugger?.Bounds.Width ?? 0;
        bool under = debugger is null || wide < TimelineBeside && (wide < TimelineBesideShort || room - stop - bar >= 2 * ListRow.Height);
        framesColumn.SetPresentation(stack: under, onlyFirst: !model.HasTimeline);
        // Too short for its bar and the values' least, the Timeline gives up its bar too, its divider at the foot to drag up.
        bool barless = under && !model.TimelineAsked && room - bar < field + ValuesLeast * ListRow.Height;
        framesColumn.SecondLeastHigh = barless ? 0 : bar;
        // Short of room for a call's titles and a row under its bar, the Timeline keeps its bar alone, never part of a row.
        framesColumn.FirstKeptHigh = barless ? Math.Max(0, room) : room - stop - bar < 2 * ListRow.Height ? Math.Max(0, room - bar) : stop;
    }

    /// <summary>The height of the divider's row between the Timeline and the frames and values.</summary>
    private const int TimelineDivider = 1;

    /// <summary>How many of a stop's values Variables keeps in sight under the Timeline, which gives way to them.</summary>
    public const int ValuesKept = 5;

    /// <summary>The fewest of a stop's values Variables keeps in sight with the Timeline's bar under it; with less room the
    /// Timeline gives up its bar too, unless it was asked for.</summary>
    public const int ValuesLeast = 2;

    /// <summary>The frames and values, and the Timeline under them or beside them, and its divider.</summary>
    public PaneSplit TimelineSplit => framesColumn;

    /// <summary>What can be pressed in the state the model shows.</summary>
    private void ShowTools()
    {
        DebugState state = model.State;
        bool paused = state == DebugState.Paused;
        ShowPastTips();
        ShowStops();
        ShowStepsInTime();
        Grey(AppActions.Detach, model.DetachWhyNot() ?? (model.Detachable ? null : Refusals.NothingDebugged));
        tools[AppActions.ApplyHotReloadChanges].IsVisible = model.HotReloadShown.On;
        tools[AppActions.ApplyHotReloadChanges].IsEnabled = model.HotReloadShown.CanApply;
        ToolButtons.Waiting(tools[AppActions.ApplyHotReloadChanges], model.HotReloadShown.Waiting);
        mute.IsChecked = model.ShowsMuted;
        justMyCode.IsChecked = model.ShowsJustMyCode;
        evaluate.IsEnabled = paused && model.ShownSnapshot is null;
        LaysTimeline();
        placeholder.IsVisible = state == DebugState.Ended && model.Frames.Count == 0 && model.ShownSnapshot is null;
        // With nothing to show, the tab says why once, across its panes, with no empty Timeline, thread list or greyed field round it.
        framesColumn.IsVisible = !placeholder.IsVisible;
        if (placeholder.IsVisible)
        {
            placeholder.Say(model.NotLive() ?? Refusals.NothingDebugged);
        }
    }

    /// <summary>The actions of a stop (the steps, Run to Cursor, Evaluate, Resume, Pause, Stop) greyed where they can't act
    /// now, each tip saying why, as the steps through the recording beside them are.</summary>
    private void ShowStops()
    {
        Words? notPaused = model.NotPaused();
        foreach (string action in StopActions[..^3])
        {
            Grey(action, notPaused);
        }
        Words? notRunning = model.NotLive() ?? model.State switch
        {
            DebugState.Paused => DebuggingWords.PausedAlready,
            DebugState.Starting => DebuggingWords.StillTakingHold,
            _ => null,
        };
        Words? program = model.ShownProgram;
        foreach ((ProgramButton button, Words? why) in (ReadOnlySpan<(ProgramButton, Words?)>)[(ProgramButton.Resume(program), notPaused), (ProgramButton.Pause(program), notRunning),
            (ProgramButton.Stop(AppActions.DebugWindowStop, program), model.NotLive()), (ProgramButton.Rerun(AppActions.DebugWindowRerun, program), model.RerunWhyNot())])
        {
            ActionTips.Rename(tools[button.Action], button);
            Grey(button.Action, why);
        }
    }

    /// <summary>The toolbar's actions <see cref="ShowStops"/> greys, those that name the program last.</summary>
    private static readonly string[] StopActions = [AppActions.StepOver, AppActions.StepInto, AppActions.SmartStepInto, AppActions.StepOut,
        AppActions.RunToCursor, AppActions.Evaluate, AppActions.Resume, AppActions.Pause, AppActions.DebugWindowStop];

    /// <summary>The steps through code, Run to Cursor and Resume, which a recorded moment shown changes, saying under their
    /// tips what each does there: the steps and Run to Cursor go through the recording, Resume runs on from the live stop.</summary>
    private void ShowPastTips()
    {
        bool past = model.ShownSnapshot is { Moment: not null };
        foreach ((string action, Words about) in PastTips)
        {
            ActionTips.About(tools[action], past ? about : null);
        }
        ActionTips.About(tools[AppActions.Resume], past && model.LiveTop is { } top ? DebuggingWords.ResumesFromLiveStop(model.PlaceOrName(top)) : null);
    }

    /// <summary>What each step through code and Run to Cursor does from a recorded moment shown.</summary>
    private static IEnumerable<(string Action, Words About)> PastTips =>
    [
        (AppActions.StepOver, DebuggingWords.PastStepOver),
        (AppActions.StepInto, DebuggingWords.PastStepInto),
        (AppActions.SmartStepInto, DebuggingWords.PastSmartStepInto),
        (AppActions.StepOut, DebuggingWords.PastStepOut),
        (AppActions.RunToCursor, DebuggingWords.PastRunToCursor),
    ];

    /// <summary>Greys a toolbar button while its action can't act, its tip saying why after its own.</summary>
    private void Grey(string action, Words? why) => ToolButtons.Grey(tools[action], why, ActionTips.Said(tools[action]));

    /// <summary>The steps through the recording greyed where they go nowhere (nothing recorded, the live stop shown), their
    /// tips saying why, and under their keys where Step Back goes from what is shown, then what a step passes.</summary>
    private void ShowStepsInTime()
    {
        foreach ((string action, string _, Words _) in DebugModel.StepsInTime)
        {
            Button tool = tools[action];
            ActionTips.About(tool, action == AppActions.StepBack && model.StepBackGoes is { } goes
                ? SharedWords.Explained(goes, DebuggingWords.RecordingKeepsCalls) : DebuggingWords.RecordingKeepsCalls);
            ToolButtons.Grey(tool, model.NotPaused() ?? model.StepsInTimeWhyNot(action), ActionTips.Said(tool));
        }
    }

    /// <summary>The Debugger or the Console tab, as the model shows it, the chosen session's console in the latter.</summary>
    private void ShowTab()
    {
        if (consolePane.Children[0] != model.Console)
        {
            consolePane.Children.Clear();
            consolePane.Children.Add(model.Console);
        }
        // The Telemetry tab is there while the chosen program's run has records; without them its place is the console's.
        telemetry.Project = model.TelemetryProject;
        telemetry.Source = model.ChosenDashboard?.Telemetry;
        tabs[RunWindows.TelemetryTab].IsVisible = telemetry.Source is not null;
        bool records = model.IsTelemetryShown && telemetry.Source is not null;
        bool console = model.IsConsoleShown || model.IsTelemetryShown && !records;
        bool taken = model.IsSnapshotsShown;
        bool memory = model.IsMemoryShown;
        tabs.Choice = memory ? MemoryTab : taken ? SnapshotsTab : records ? RunWindows.TelemetryTab : console ? ConsoleTab : DebuggerTab;
        debugger.IsVisible = !memory && !console && !records && !taken;
        Memory.IsVisible = memory;
        Memory.UpdateStop();
        LaysTimeline();
        consolePane.IsVisible = console;
        telemetry.IsVisible = records;
        snapshotsPane.IsVisible = taken;
        noSnapshots.IsVisible = model.Snapshots.Count == 0;
        ShowOffer();
    }

    /// <summary>What the chosen program's console offers, over the Debugger tab too.</summary>
    private void ShowOffer()
    {
        ShownWords.Set(offerLink, ContentControl.ContentProperty, model.Console.OfferWords?.Link);
        offer.Say(model.Console.OfferWords?.Said);
    }

    /// <summary>What the Debugger tab offers over its frames and values, null while it offers nothing.</summary>
    public string? Offered => offer.Said;

    /// <summary>The chosen program's Telemetry, the Telemetry tab's.</summary>
    public TelemetryPane Telemetry => telemetry;

    /// <summary>The Memory tab shown at an address, or where a row's expression refers to now.</summary>
    internal void ShowMemoryAt(string address, string? expression)
    {
        model.ShowMemory();
        IdeErrors.Observe(Memory.OpenAsync(address, expression));
    }

    private void FocusEvaluate()
    {
        evaluate.Text = model.EvaluateText;
        evaluate.SelectAll();
        evaluate.Focus();
    }

    /// <summary>Add to Watches from the Evaluate field, by the keys the keymap in force gives it there
    /// (<see cref="AppActions.KeysIn"/>), ahead of what they run elsewhere.</summary>
    public bool TakesKey(KeyEventArgs e) => evaluate.IsKeyboardFocusWithin && AppActions.Presses(AppActions.AddToWatches, e);

    private void OnEvaluateKey(object? sender, KeyEventArgs e)
    {
        bool watch = AppActions.Presses(AppActions.AddToWatches, e);
        if ((!watch && e.Key != Key.Enter) || string.IsNullOrWhiteSpace(evaluate.Text))
        {
            return;
        }
        model.Evaluate(evaluate.Text.Trim(), watch);
        if (watch)
        {
            evaluate.Text = string.Empty;
        }
        e.Handled = true;
    }

    /// <summary>The Frames menu: Copy Stack, every frame a line, folded or not, Go to Source for the one chosen, and Show
    /// All Frames.</summary>
    private IReadOnlyList<Control> FramesMenu()
    {
        if (model.Frames.Count == 0)
        {
            return [];
        }
        DapStackFrame? chosen = (frames.SelectedItem as FrameRow)?.Frame;
        return
        [
            ListMenus.Item(ToolWindowWords.CopyStack, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, model.StackCopied(model.Frames)))),
            ListMenus.Source(() => model.GoToFrame(chosen!), chosen is null ? Refusals.NoFrameChosen : chosen.Source is null ? Refusals.FrameUnplaced : null),
            ListMenus.Toggle(ToolWindowWords.ShowAllFrames, model.ShowsAllFrames, model.ShowAllFrames),
        ];
    }

    private IReadOnlyList<Control> ThreadsMenu() =>
        threads.SelectedItem is DapThread thread ? [ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, ThreadLabel(thread).Shown)))] : [];

    /// <summary>Apply Hot Reload Changes, a flame: shown while the session has Hot Reload, its dot while edits wait.</summary>
    private Button HotReloadTool()
    {
        Button button = tools[AppActions.ApplyHotReloadChanges] = ToolButtons.Waits(ToolButtons.Coloured(AppActions.ApplyHotReloadChanges, IconKeys.HotReload,
            TokenKeys.HotReload, ActionTitles.ApplyHotReloadChanges, model.Request));
        button.IsVisible = false;
        return button;
    }

    private Button Tool(ProgramButton button) => Tool(button.Action, button.Icon, button.Said);

    private Button Tool(string action, string icon, Words tip) => tools[action] = ToolButtons.Of(action, icon, tip, model.Request);

    /// <summary>A thread as the threads list names it (<see cref="ThreadNames.Listed"/>).</summary>
    private Words ThreadLabel(DapThread thread) => ThreadNames.Listed(thread, model.Threads);

    /// <summary>Says again the place each row names, a frame's, a moment's, a call's caller's and the live stop's, whose code
    /// an edit made while paused may have moved.</summary>
    private void ShowPlacesAgain()
    {
        FrameRow.ShowPlacesAgain(frames, model.PlaceShown);
        foreach (TimelineRow row in momentRows)
        {
            row.PlacesMoved();
        }
        foreach (CallRow row in callRows)
        {
            row.PlacesMoved();
        }
    }

    /// <summary>Opens a run of frames folded, or closes it.</summary>
    private void ToggleFold(FrameRow run)
    {
        model.ToggleFold(run);
        frames.Retell();
    }

    /// <summary>A frame's row as every list of frames shows it (<see cref="FrameRow.View"/>), a run folded saying what it
    /// stands for in this stop's stack.</summary>
    private Control FrameRowView() => FrameRow.View(model.PlaceShown, run => run.Said(model.Frames), ToggleFold);
}
