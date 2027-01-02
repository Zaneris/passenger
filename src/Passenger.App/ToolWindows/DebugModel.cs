using System.Collections.ObjectModel;
using System.Globalization;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>A program's tab in the Debug window: its name (its run configuration's, or the program attached to), its own
/// console, and whether its session has ended, the tab then kept greyed until another starts in its place or it is closed.
/// The debugger keeps the session, and what it knows of it while the tab is not shown, here.</summary>
public sealed class DebugTab(string name, OutputView console) : Observable, IHotReloadTarget
{
    private bool isChosen;
    private bool hasEnded;
    private bool hasUnseenFailure;
    private string called = name;

    /// <summary>The name it is found by, no other live tab's. One Attach to Process opened takes its process' id into it once
    /// another program of its name is debugged beside it (<see cref="DebugController.TellApart"/>).</summary>
    public string Name
    {
        get => called;
        internal set => Set(ref called, value);
    }

    /// <summary>The program's name Attach to Process attached to it by; null for a program started here, whose tab keeps its name.</summary>
    internal string? AttachedAs { get; init; }

    /// <summary>What its program wrote, and the debugger's words on it.</summary>
    public OutputView Console { get; } = console;

    /// <summary>Its session, from its first moment; null until the debugger hands it over.</summary>
    public DebugSession? Session { get; internal set; }

    /// <summary>Unformatted output from this program, on the debugger transport's callback thread.</summary>
    public event EventHandler<OutputEvent>? ProgramOutput;

    /// <summary>This session started, paused, ran on or ended.</summary>
    public event EventHandler? StateChanged;

    /// <summary>The owner's restart for edits Hot Reload cannot apply, instead of a configuration restart.</summary>
    public Func<HotReloadOutcome, Task<bool>>? RestartFor { get; set; }

    internal bool OpeningStopped { get; set; }

    /// <summary>Which of its session's stops the debugger last told the window of (<see cref="DebugSession.Stops"/>).</summary>
    internal int StopTold { get; set; }

    /// <summary>The last of its session's stops whose exception was said to be ASP.NET Core's own (<see cref="Debugging.HotReloadRace"/>).</summary>
    internal int RaceTold { get; set; }
    internal void OnProgramOutput(OutputEvent output) => ProgramOutput?.Invoke(this, output);
    internal void OnStateChanged()
    {
        StateChanged?.Invoke(this, EventArgs.Empty);
        Raise(nameof(State));
    }

    /// <summary>Where its program stands, as its tab says it: starting until its session has begun, ended once it has.</summary>
    public DebugState State => HasEnded ? DebugState.Ended : Session?.State ?? DebugState.Starting;

    /// <summary>The session's built lines, from its start to its end.</summary>
    internal BuiltLines? Lines
    {
        get;
        set
        {
            field = value;
            if (texts?.Lines != value)
            {
                texts?.LetGo();
                LookedAhead = 0;
            }
        }
    }

    /// <summary>What holds them to files changed with no edit followed, as long.</summary>
    internal BuiltTexts? Texts => Lines is { } lines ? texts?.Lines == lines ? texts : texts = MakesTexts?.Invoke(lines) : null;

    private BuiltTexts? texts;

    /// <summary>Whether its files are being looked at as its modules come, and how many had come at the last look.</summary>
    internal bool LooksAhead { get; set; }

    internal int LookedAhead { get; set; }

    internal Func<BuiltLines, BuiltTexts>? MakesTexts { get; set; }

    /// <summary>The session's Hot Reload, when it has one.</summary>
    internal Debugging.HotReload? HotReload { get; set; }

    Debugging.HotReload? IHotReloadTarget.HotReload => HotReload;

    bool IHotReloadTarget.Quiet => false;

    void IHotReloadTarget.Say(Words line, bool error) => Console.Say(line, error);

    /// <summary>Its program as an Avalonia or WPF app with Passenger's inspector in it, from its launch until the tab goes
    /// (ended with its session, its failed bindings kept while the tab is); null for any other program.</summary>
    public LiveTree.LiveApp? App { get; internal set; }

    /// <summary>Whether its program was launched with its output in this console, rather than attached to or in the terminal.</summary>
    internal bool OwnsConsole { get; init; }

    /// <summary>The plan Debug launched its program by, where it serves; null for a program attached to.</summary>
    public Run.LaunchPlan? Plan { get; internal set; }

    /// <summary>Where its program reads its standard input when the debugger attached to it rather than launching it, as a
    /// clause ("in its container, shop-web-1"): its console types into nothing. Null for one launched.</summary>
    public Words? InputFrom { get; internal set; }

    /// <summary>Passenger's hook in its program, told of each update Hot Reload applied so the program's update handlers run;
    /// null for a program launched without it.</summary>
    internal Debugging.UpdateHandlerHook? Handlers { get; set; }

    /// <summary>Whether its console has said once that its program's update handlers are not called.</summary>
    internal bool ToldUnhandled { get; set; }

    /// <summary>The SDK's browser refresh of its program's pages, a web app's debugged with Hot Reload; null for any other.</summary>
    internal Debugging.BrowserRefresh? Browser { get; set; }

    /// <summary>Lets go of what Hot Reload holds open for its program (its update handlers' hook, its pages' refresh) once
    /// its session has ended or the tab has gone, however that came; again, nothing.</summary>
    internal void LetGoOfHooks()
    {
        Handlers?.Dispose();
        Handlers = null;
        Browser?.Dispose();
        Browser = null;
    }

    /// <summary>The programs it is debugged with (a container run's services, by its configuration's name): Hot Reload's
    /// changes go to each of them together.</summary>
    public string? Group { get; internal set; }

    /// <summary>Whether it debugs one of the programs its configuration (its <see cref="Group"/>) starts side by side, a game's
    /// copies (<see cref="Run.GameCopies"/>) or a multi-project configuration's projects: Stop on any of them ends them all.</summary>
    public bool Copy { get; internal set; }

    /// <summary>Whether Stop lets its program go, running on, as another program started it and keeps it (a game Godot's
    /// editor plays), rather than ending it; one Hot Reload changed ends, as no debugger may let it go.</summary>
    public bool StopLetsGo { get; internal set; }

    /// <summary>Whether it debugs a test run's host, which the run starts and ends.</summary>
    public bool TestHost { get; internal set; }

    /// <summary>Whether only what started its program starts it again (a test run's host, a game Godot's editor plays),
    /// never Passenger's Debug.</summary>
    public bool StartedElsewhere => TestHost || StopLetsGo;

    /// <summary>The tab of the program this tab's session debugs another part of (a Godot game's C#, whose GDScript this tab
    /// debugs): what names no session takes that one while neither is paused, and the two count as one program.</summary>
    public DebugTab? Companion { get; internal set; }

    /// <summary>What follows its program's output from outside into its console (a container's log), while it does.</summary>
    internal System.Diagnostics.Process? Following { get; set; }

    /// <summary>Whether what it follows (<see cref="Following"/>) started its program, which ends with it (func, which starts a
    /// Functions app's worker): Stop and the session's end end it, and its program is never let go to run on alone.</summary>
    internal bool FollowedStarts { get; set; }

    /// <summary>Whether it is the tab shown: its frames, values, console and toolbar are the window's.</summary>
    public bool IsChosen
    {
        get => isChosen;
        set => Set(ref isChosen, value);
    }

    public bool HasEnded
    {
        get => hasEnded;
        set => Set(ref hasEnded, value);
    }

    /// <summary>Why its program's start opened no session, as its console said it; null for one that began.</summary>
    internal Words? NotStarted { get; set; }

    /// <summary>Whether its page failed in the browser with its console out of sight since, which its tab marks.</summary>
    public bool HasUnseenFailure
    {
        get => hasUnseenFailure;
        internal set => Set(ref hasUnseenFailure, value);
    }

    /// <summary>Whether its session runs, is paused, or is still starting.</summary>
    public bool IsLive => !HasEnded && Session is not { State: DebugState.Ended };
}

/// <summary>What the Debug window's Timeline pane lists: one method's recorded calls, a row each, or every moment of the run.</summary>
public enum TimelineShows
{
    Calls,
    Moments,
}

/// <summary>The method the Timeline's calls are of: what names it to the debugger, and its name as the Timeline's calls name
/// it (<see cref="RecordedCalls.NameOf"/>).</summary>
public sealed record CallsSubject(CallsOf Of, string Name)
{
    /// <summary>Its name in the person's language.</summary>
    public Words Said => RecordedCalls.Said(Name);
}

/// <summary>What the Debug window shows, kept whether or not its view is built: each program's tab and console, the
/// chosen one's threads, frames and values, which of its tabs (Debugger or Console) is shown, and what its toolbar can press.
/// The debugger writes and reads it; <see cref="DebugView"/> shows it once the window is first shown, and what is done there
/// (a frame chosen, an expression evaluated, a toolbar button) comes back through its events.</summary>
public sealed class DebugModel
{
    private readonly OutputView first;
    private readonly List<OutputView> consoles = [];
    private OutputView shown;
    private DebugState state = DebugState.Ended;
    private bool detachable;

    public DebugModel()
    {
        first = NewConsole();
        shown = first;
        shown.OfferChanged += OnOffer;
    }

    /// <summary>A toolbar button pressed: the app action it runs.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Avalonia's debug overlays in the app being debugged, shown while one with the inspector in it runs: the
    /// view's toolbar holds it once built.</summary>
    public OverlaysButton Overlays { get; } = new();

    /// <summary>Mute Game Audio, shown while the chosen tab's program is a Godot game, pressed while its audio is muted: the
    /// view's toolbar holds it once built.</summary>
    public Avalonia.Controls.Primitives.ToggleButton GameAudio { get; } = GameAudioToggle();

    private static Avalonia.Controls.Primitives.ToggleButton GameAudioToggle()
    {
        Avalonia.Controls.Primitives.ToggleButton toggle = ToolButtons.Toggle(IconKeys.MuteAudio, ActionTitles.MuteGameAudio);
        ActionTips.Set(toggle, AppActions.MuteGameAudio, ActionTitles.MuteGameAudio);
        toggle.IsVisible = false;
        return toggle;
    }

    public event EventHandler<DapThread>? ThreadChosen;

    public event EventHandler<DapStackFrame>? FrameChosen;

    /// <summary>An expression to evaluate once (false), or to keep as a watch (true).</summary>
    public event EventHandler<(string Expression, bool Watch)>? EvaluateRequested;

    /// <summary>A watch to stop watching.</summary>
    public event EventHandler<string>? WatchRemoved;

    /// <summary>Set Value: a row's new value typed in its place (a C# expression), Enter pressed.</summary>
    public event EventHandler<(VariableNode Node, string Value)>? SetValueRequested;

    /// <summary>Set Data Breakpoint, or Remove Data Breakpoint, chosen on a row.</summary>
    public event EventHandler<VariableNode>? DataBreakpointRequested;

    /// <summary>A row to run again with every thread let go (<see cref="VariablesList.RunWithThreadsRequested"/>).</summary>
    public event EventHandler<VariableNode>? RunWithThreadsRequested;

    /// <summary>A row's expression to pin to the line the chosen frame stands at, or to let go where it is pinned there
    /// (<see cref="VariablesList.PinRequested"/>).</summary>
    public event EventHandler<VariableNode>? PinRequested;

    /// <summary>A row's object to mark, or a marked one to let go (<see cref="VariablesList.MarkRequested"/>).</summary>
    public event EventHandler<VariableNode>? MarkRequested;

    /// <summary>Whether a row's expression is pinned already to the line the chosen frame stands at.</summary>
    public Func<VariableNode, bool> Pinned { get; set; } = _ => false;

    /// <summary>Why the chosen session's debugger marks no object, where it cannot.</summary>
    public Func<Words?> MarksWhyNot { get; set; } = () => null;

    /// <summary>When Did This Change? on a row's value, by what a recording is asked of it (<see cref="VariableNode.Recorded"/>).</summary>
    public Action<string> WhenChanged { get; set; } = _ => { };

    /// <summary>Why the chosen program's recording says of no value when it changed.</summary>
    public Func<Words?> WhyNotWhenChanged { get; set; } = () => null;

    /// <summary>The steps through a recording, each an action with its icon and title: back, then forward.</summary>
    public static readonly IReadOnlyList<(string Action, string Icon, Words Title)> StepsInTime =
    [
        (AppActions.StepBack, IconKeys.StepBack, ActionTitles.StepBack),
        (AppActions.StepForward, IconKeys.StepForward, ActionTitles.StepForward),
    ];

    /// <summary>Why a step through the recording (<see cref="StepsInTime"/>, by its action) goes nowhere now, as the action
    /// says it; null where it goes.</summary>
    public Func<string, Words?> StepsInTimeWhyNot { get; set; } = _ => null;

    /// <summary>Why Detach greys now, as the action says it; null where it lets the program go.</summary>
    public Func<Words?> DetachWhyNot { get; set; } = () => null;

    /// <summary>Why the window's Rerun can't start the program shown again.</summary>
    public Func<Words?> RerunWhyNot { get; set; } = () => null;

    /// <summary>The name of the program shown, which the window's Rerun, Resume, Pause and Stop name; null while it shows none.</summary>
    public Words? ShownProgram => Chosen is { } shown ? Words.Verbatim(shown.Name) : null;

    /// <summary>Read Again, over Variables once every thread ran in an evaluation: the frame's values to be read anew.</summary>
    public event EventHandler? ReadAgainRequested;

    /// <summary>A query's SQL, read, to open whole in a read-only editor tab.</summary>
    public event EventHandler<VariableNode>? TextOpened;

    /// <summary>A link in a session's console was clicked.</summary>
    public event EventHandler<LinkTarget>? ConsoleLinkClicked;

    /// <summary>A snapshot opened from the Snapshots tab, to be shown as a past stop.</summary>
    public event EventHandler<TakenSnapshot>? SnapshotChosen;

    /// <summary>A recorded moment chosen in the Timeline, to be shown as a past stop.</summary>
    public event EventHandler<DapMoment>? MomentChosen;

    /// <summary>The live stop asked for again in place of a recorded moment.</summary>
    public event EventHandler? LiveStopRequested;

    /// <summary>The Timeline pane asks for moments it has not read: those before or after its window, those round a moment a
    /// step went to, or all of them for its filter (<see cref="TimelineArguments.Count"/> null).</summary>
    public event EventHandler<TimelineArguments>? TimelineWanted;

    /// <summary>The Timeline pane asks for calls of its method it has not read: those before or after its page, those round a
    /// call's moment, or all of them for its filter (<see cref="CallsArguments.Count"/> null); the debugger fills in which
    /// method (<see cref="CallsArguments.Of"/>).</summary>
    public event EventHandler<CallsArguments>? CallsWanted;

    /// <summary>The Timeline's overview asks for the run counted in this many stretches, its width changed.</summary>
    public event EventHandler<int>? BinsWanted;

    /// <summary>The Timeline asks for a column of its method's calls (-1 for what they returned) along the run, or none (null).</summary>
    public event EventHandler<int?>? PlotWanted;

    /// <summary>The Timeline asks to list one method's calls or every moment, the debugger reading what it lists.</summary>
    public event EventHandler<TimelineShows>? TimelineShowsWanted;

    /// <summary>A moment's method asked for as the one whose calls the Timeline lists (Show Calls of This Method).</summary>
    public event EventHandler<DapMoment>? MethodOfMomentWanted;

    /// <summary>The Timeline's method, its calls read, its overview or its plot changed.</summary>
    internal event EventHandler? CallsChanged;

    /// <summary>The Timeline pane asked for as its action shows it, the keys put in its list.</summary>
    internal event EventHandler? TimelineFocused;

    /// <summary>The timeline read again, or the moment shown changed.</summary>
    internal event EventHandler? TimelineChanged;

    /// <summary>A session's tab was pressed.</summary>
    public event EventHandler<DebugTab>? SessionChosen;

    /// <summary>A session's tab was closed with its ×.</summary>
    public event EventHandler<DebugTab>? SessionClosed;

    /// <summary>What the toolbar can press changed, or Mute Breakpoints' or Hot Reload's look, or Step Back's tip.</summary>
    internal event EventHandler? ToolsChanged;

    /// <summary>The threads and frames shown again, with the ones chosen.</summary>
    internal event EventHandler? FramesShown;

    /// <summary>The Debugger or Console tab shown, or another session's console in it.</summary>
    internal event EventHandler? TabShown;

    /// <summary>The Evaluate field given an expression and the keys.</summary>
    internal event EventHandler? EvaluateFocused;

    /// <summary>Each frame's place to be said again, an edit made while paused perhaps having moved its code.</summary>
    internal event EventHandler? PlacesMoved;

    /// <summary>What Variables says over its rows changed (<see cref="Moved"/>, <see cref="Quiet"/>), or the snapshot shown (<see cref="ShownSnapshot"/>).</summary>
    internal event EventHandler? MovedChanged;

    /// <summary>What the chosen program's console offers over its output changed, which the Debugger tab offers too.</summary>
    internal event EventHandler? OfferChanged;

    /// <summary>What Set Data Breakpoint offers on a row, the debugger asked: the menu's item says so once it answers.</summary>
    public Func<VariableNode, Task<DataWatchOffer>>? DataWatch { get; set; }

    /// <summary>Where a frame is in its file now, from zero, as the editor counts lines (the debugger's are its build's
    /// compiler's), the debugger asked: the line a frame's row and Copy Stack name.</summary>
    public Func<DapStackFrame, TextPosition?>? PlaceOf { get; set; }

    public VariablesTree Tree { get; } = new();

    /// <summary>The chosen program's output, as the Console tab shows it.</summary>
    public OutputView Console => shown;

    /// <summary>Every session's console, the first made with the window.</summary>
    public IReadOnlyList<OutputView> Consoles => consoles;

    /// <summary>The programs debugged, a tab each, in the order they started.</summary>
    public ObservableCollection<DebugTab> Sessions { get; } = [];

    /// <summary>Why the chosen program takes no debugger action now: nothing is being debugged, or the tab chosen is one
    /// that ended.</summary>
    public Words? NotLive() => !Sessions.Any(tab => tab.IsLive && tab.Session is not null) ? Refusals.NothingDebugged
        : Chosen is not { Session.State: not DebugState.Ended } ? Refusals.DebuggingEnded(Chosen?.Name ?? string.Empty)
        : null;

    /// <summary>Why the chosen program takes no action of a stop now: it takes none (<see cref="NotLive"/>), or it runs or
    /// is still starting.</summary>
    public Words? NotPaused() => NotLive() ?? (Chosen!.Session!.State != DebugState.Paused ? Refusals.NotPaused : null);

    /// <summary>Why the chosen program's memory is not read now: it takes no action of a stop (<see cref="NotPaused"/>), or its
    /// debugger reads none.</summary>
    public Words? WhyNoMemory() => NotLive() ?? (Chosen!.Session is { ReadsMemory: false } ? Refusals.MemoryOfDotnet : NotPaused());

    /// <summary>The tab shown, whose program's frames, values and console are the window's.</summary>
    private DebugTab? Chosen => Sessions.FirstOrDefault(tab => tab.IsChosen);

    /// <summary>The most snapshots the window keeps of a folder: past them, the oldest go.</summary>
    public const int MostSnapshots = 500;

    /// <summary>The folder's snapshots, kept through its sessions and after them, the newest first.</summary>
    public ObservableCollection<TakenSnapshot> Snapshots { get; } = [];

    /// <summary>The snapshot the frames and values show, as a past stop; null while they show a stop or nothing.</summary>
    public TakenSnapshot? ShownSnapshot { get; private set; }

    /// <summary>Whether the Snapshots tab is shown.</summary>
    public bool IsSnapshotsShown { get; private set; }

    /// <summary>The chosen program's recorded moments on its stopped thread as last read: those the Timeline pane shows,
    /// a window of those its run keeps (<see cref="TimelineResponse.First"/> of <see cref="TimelineResponse.Total"/>), or
    /// all of them for its filter; null while none is read.</summary>
    public TimelineResponse? TimelineRead { get; private set; }

    /// <summary>The moments last read (<see cref="TimelineRead"/>), oldest first.</summary>
    public IReadOnlyList<DapMoment> Moments => TimelineRead?.Moments ?? [];

    /// <summary>What the Timeline pane says over its moments: how many led to the stop, what the recording let go.</summary>
    public Words? TimelineSaid => TimelineRead is { } read ? Said(read) : null;

    /// <summary>The recorded moment shown as a past stop, null while none is.</summary>
    public DapMoment? MomentShown { get; private set; }

    /// <summary>How many moments the Timeline pane reads at a time: its newest at a stop, more as it is scrolled to its
    /// edge or a step goes past those read.</summary>
    public const int MomentsRead = 200;

    /// <summary>The frame the live stop stands in, which its Timeline row names (<see cref="PlaceShown"/>); null where it is
    /// not read.</summary>
    public DapStackFrame? LiveTop { get; private set; }

    /// <summary>What the Timeline pane lists: its method's calls (as it opens) or every moment.</summary>
    public TimelineShows TimelineShows { get; private set; } = TimelineShows.Calls;

    /// <summary>The method the Timeline's calls are of: the member the caret is in, or one chosen; null while none is.</summary>
    public CallsSubject? Subject { get; private set; }

    /// <summary>The Timeline method's calls as last read at the stop shown: a page of them (<see cref="CallsResponse.First"/> of
    /// <see cref="CallsResponse.Total"/>), or all of them for its filter; null while none is read.</summary>
    public CallsResponse? CallsRead { get; private set; }

    /// <summary>How many calls the Timeline reads at a time, as it does moments.</summary>
    public const int CallsReadAtOnce = MomentsRead;

    /// <summary>The run counted by stretch for the Timeline's overview, as last read; null while none is.</summary>
    public TimelineBinsResponse? BinsRead { get; private set; }

    /// <summary>How many stretches the overview last asked the run counted in.</summary>
    public int Bins { get; private set; } = 120;

    /// <summary>The column of the calls plotted along the run (its place among their columns, -1 for what they returned);
    /// null while none is.</summary>
    public int? Plotted { get; private set; }

    /// <summary>The plotted column along the run as last read; null while none is.</summary>
    public TrendResponse? TrendRead { get; private set; }

    /// <summary>Whether the chosen program records or recorded, so the Debugger tab has its Timeline pane.</summary>
    public bool HasRecorded { get; private set; }

    /// <summary>Whether the Timeline pane was asked for by its action, so it stands where nothing is recorded too, and keeps its
    /// bar however short the tab.</summary>
    public bool TimelineAsked => timelineAsked;

    private bool timelineAsked;

    /// <summary>Whether the Debugger tab has its Timeline pane: while Settings records calls and a program is chosen, the
    /// chosen program recorded, or the pane was asked for.</summary>
    public bool HasTimeline => ShowsRecording && Chosen is not null || HasRecorded || timelineAsked;

    /// <summary>Whether the Timeline pane is shown: the Debugger tab, and the pane in it.</summary>
    public bool IsTimelineShown => HasTimeline && !IsConsoleShown && !IsMemoryShown && !IsTelemetryShown && !IsSnapshotsShown;

    /// <summary>Whether Settings has the programs debugged record their calls.</summary>
    public bool ShowsRecording { get; private set; }

    public ObservableCollection<DapThread> Threads { get; } = [];

    public ObservableCollection<DapStackFrame> Frames { get; } = [];

    /// <summary>The frames as the frames list shows them: a run outside the person's code one row, open where it holds the
    /// frame chosen, while <see cref="ShowsAllFrames"/> is off.</summary>
    public TreeRows<FrameRow> FrameRows { get; } = [];

    /// <summary>The frames list's rows, those under each open run's.</summary>
    private List<FrameRow> frameRowsTop = [];

    /// <summary>Whether the frames list shows every frame a row of its own (Show All Frames, its menu's).</summary>
    public bool ShowsAllFrames { get; private set; }

    /// <summary>The thread the program stopped on, which the threads list marks; null while none is.</summary>
    public int? StoppedThread { get; private set; }

    /// <summary>The thread whose frames are shown.</summary>
    internal DapThread? SelectedThread { get; private set; }

    /// <summary>The frame chosen among them.</summary>
    public DapStackFrame? SelectedFrame { get; private set; }

    /// <summary>Whether the Console tab is shown, rather than the Debugger's.</summary>
    public bool IsConsoleShown { get; private set; }
    public bool IsMemoryShown { get; private set; }

    /// <summary>Whether the Telemetry tab is shown, the chosen program's logs and traces, rather than the Debugger's or its console.</summary>
    public bool IsTelemetryShown { get; private set; }

    /// <summary>The chosen program's run's dashboard, while it collects logs and traces; null for any other.</summary>
    public Telemetry.RunDashboard? ChosenDashboard => Chosen?.Plan?.Dashboard is { IsStopped: false } dashboard ? dashboard : null;

    /// <summary>The chosen program's project file, in whose code its telemetry is looked for; null for one of none.</summary>
    internal string? TelemetryProject => Chosen?.Plan?.Project;

    /// <summary>What Variables says over its rows once every thread ran in an evaluation: that the values read before it
    /// may have moved; null while it says nothing.</summary>
    public Words? Moved { get; private set; }

    /// <summary>What Variables says over the live stop's values where Step Back goes further than it looks, nothing of the
    /// person's code recorded in its frame for long: where to and how long before; null while it says nothing.</summary>
    public Words? Quiet { get; private set; }

    /// <summary>Where Step Back goes from what is shown and how long before it that was, which its tip says; null while that
    /// is not known.</summary>
    public Words? StepBackGoes { get; private set; }

    /// <summary>What the Evaluate field was last given to evaluate.</summary>
    internal string? EvaluateText { get; private set; }

    /// <summary>The debugged program's state, as the toolbar last showed it.</summary>
    internal DebugState State => state;

    /// <summary>Whether Detach can be pressed: the debugger has hold of a program it attached to.</summary>
    internal bool Detachable => detachable;

    /// <summary>Whether Apply Hot Reload Changes shows, whether it can be pressed, and what waits for it.</summary>
    internal (bool On, bool CanApply, Words? Waiting) HotReloadShown { get; private set; }

    /// <summary>Whether Mute Breakpoints shows pressed.</summary>
    public bool ShowsMuted { get; private set; }

    /// <summary>Whether Just My Code shows pressed: steps and stops keep to the user's own code.</summary>
    public bool ShowsJustMyCode { get; private set; } = true;

    /// <summary>What the Debug window says over the frames and values while the debugger works to show a stop; null while it
    /// says nothing.</summary>
    public Words? EngineWork { get; private set; }

    /// <summary><see cref="EngineWork"/> changed.</summary>
    internal event EventHandler? EngineWorkChanged;

    /// <summary>A console for another session's program, set up as the first is: its links and the folders they are looked
    /// for in; Rerun and Stop the Debug window's own, never the console's.</summary>
    public OutputView NewConsole()
    {
        OutputView console = new();
        if (consoles.Count > 0)
        {
            console.Links.Folders = first.Links.Folders;
            console.Links.NamedFrom = first.Links.NamedFrom;
        }
        console.LinkClicked += (_, target) => ConsoleLinkClicked?.Invoke(this, target);
        consoles.Add(console);
        return console;
    }

    /// <summary>Shows a session's console in the Console tab.</summary>
    public void ShowConsole(OutputView console)
    {
        if (shown != console)
        {
            shown.OfferChanged -= OnOffer;
            shown = console;
            shown.OfferChanged += OnOffer;
            TabShown?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnOffer(object? sender, EventArgs e) => OfferChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Lets a session's console go, its tab closed or replaced; the first stays, for the next.</summary>
    public void ForgetConsole(OutputView console)
    {
        if (console != first)
        {
            consoles.Remove(console);
        }
    }

    /// <summary>The console a new session writes to when no other is live and so its tab replaces the rest: the first.</summary>
    public OutputView FirstConsole => first;

    /// <summary>Shows a thread's frames, one of them chosen, without raising the choice back, among the program's threads
    /// but Passenger's own (its update handlers' hook's) unless it is the one shown, the one the program stopped on marked.</summary>
    public void ShowFrames(IReadOnlyList<DapThread> all, DapThread? thread, IReadOnlyList<DapStackFrame> stack, DapStackFrame? chosen, int? stopped = null)
    {
        StoppedThread = stopped;
        Threads.Clear();
        foreach (DapThread each in all.Where(t => t.Name != Passenger.UpdateHandlers.Wire.ThreadName || t.Id == thread?.Id))
        {
            Threads.Add(each);
        }
        SelectedThread = thread is null ? null : Threads.FirstOrDefault(t => t.Id == thread.Id);
        Frames.Clear();
        foreach (DapStackFrame frame in stack)
        {
            Frames.Add(frame);
        }
        SelectedFrame = chosen;
        ListFrameRows();
        FramesShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Show All Frames turned on or off: the frames listed again, every one a row or the runs outside the person's
    /// code folded.</summary>
    internal void ShowAllFrames(bool all)
    {
        ShowsAllFrames = all;
        ListFrameRows();
        FramesShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Opens a run folded, or closes it, as its chevron, a click on it and Right and Left do.</summary>
    internal void ToggleFold(FrameRow run)
    {
        run.IsExpanded = !run.IsExpanded;
        FrameRows.Follow(run, () => run.Below);
    }

    /// <summary>The row the frame chosen is shown in, its run opened first where one folds it.</summary>
    internal FrameRow? RowOf(DapStackFrame? frame)
    {
        if (frame is null)
        {
            return null;
        }
        if (frameRowsTop.FirstOrDefault(row => !row.IsExpanded && row.Folded.Contains(frame)) is { } folded)
        {
            ToggleFold(folded);
        }
        return FrameRows.FirstOrDefault(row => row.Frame == frame);
    }

    private void ListFrameRows()
    {
        frameRowsTop = FrameRow.Of(Frames, SelectedFrame, ShowsAllFrames);
        FrameRows.Show([.. TreeRows<FrameRow>.Shown(frameRowsTop, row => row.Below)]);
        MarkPass();
    }

    /// <summary>The frame whose row says which run of a Blazor component the stop is in, and the words; null for a stop in none.</summary>
    private (DapStackFrame Frame, Words Said)? pass;

    /// <summary>Has a frame's row say which run of its Blazor component the stop is in (<see cref="BlazorPass"/>).</summary>
    internal void ShowPass(DapStackFrame? frame, Words said)
    {
        pass = frame is null ? null : (frame, said);
        MarkPass();
    }

    private void MarkPass()
    {
        if (pass is { } shown && FrameRows.FirstOrDefault(row => row.Frame == shown.Frame) is { } row)
        {
            row.Pass = shown.Said;
        }
    }

    /// <summary>What can be pressed in each state. The panes show what the controller gives them: a stop's frames and
    /// values, cleared a moment after the program goes on.</summary>
    public void SetState(DebugState state)
    {
        this.state = state;
        detachable &= state is DebugState.Running or DebugState.Paused or DebugState.Starting;
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Detach is pressed only while the debugger has hold of a program it attached to.</summary>
    public void ShowDetachable(bool attached)
    {
        detachable = attached;
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Greys Rerun anew (<see cref="RerunWhyNot"/>), as a program just attached to can be attached to again.</summary>
    public void ShowRerun() => ToolsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Shows Mute Breakpoints pressed while the breakpoints are muted.</summary>
    public void ShowMuted(bool muted)
    {
        ShowsMuted = muted;
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows Just My Code on or off.</summary>
    public void ShowJustMyCode(bool on)
    {
        ShowsJustMyCode = on;
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Says over the frames and values what the debugger is busy with to show a stop, or nothing.</summary>
    public void ShowEngineWork(Words? said)
    {
        EngineWork = said;
        EngineWorkChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows whether Settings records calls.</summary>
    public void ShowRecording(bool on)
    {
        ShowsRecording = on;
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The moments read for the Timeline pane at the stop shown.</summary>
    public void ShowTimeline(TimelineResponse read)
    {
        TimelineRead = read;
        TimelineChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>At a stop on an exception, what it offers of the moments that led to its throw; null for none.</summary>
    public Debugging.ThrowMoments? ThrowShown { get; private set; }

    /// <summary>The stop's exception's offer of the moments that led to its throw, or none.</summary>
    public void ShowThrow(Debugging.ThrowMoments? thrown)
    {
        if (ThrowShown != thrown)
        {
            ThrowShown = thrown;
            TimelineChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The recorded moment shown as a past stop, or the live stop (null).</summary>
    public void ShowMoment(DapMoment? shown)
    {
        if (MomentShown?.Index != shown?.Index)
        {
            MomentShown = shown;
            TimelineChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The frame the live stop stands in, as its Timeline row names it.</summary>
    public void ShowLivePlace(DapStackFrame? top)
    {
        if (LiveTop != top)
        {
            LiveTop = top;
            TimelineChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether the chosen program records or recorded, which brings the Timeline pane in.</summary>
    public void ShowRecorded(bool recorded)
    {
        if (HasRecorded != recorded)
        {
            HasRecorded = recorded;
            TabShown?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Lets the timeline go: it was read at a stop the chosen program has left, or of another program.</summary>
    public void ForgetTimeline()
    {
        TimelineRead = null;
        MomentShown = null;
        CallsRead = null;
        BinsRead = null;
        TrendRead = null;
        TimelineChanged?.Invoke(this, EventArgs.Empty);
        CallsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the Timeline lists, its method's calls or every moment.</summary>
    public void ShowTimelineOf(TimelineShows shows)
    {
        if (TimelineShows != shows)
        {
            TimelineShows = shows;
            CallsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The method the Timeline's calls are of, its calls, overview and plot let go until read for it.</summary>
    public void ShowSubject(CallsSubject? subject)
    {
        if (Subject != subject)
        {
            Subject = subject;
            CallsRead = null;
            TrendRead = null;
            CallsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The Timeline method's calls read at the stop shown.</summary>
    public void ShowCalls(CallsResponse read)
    {
        CallsRead = read;
        CallsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The run counted by stretch for the overview.</summary>
    public void ShowBins(TimelineBinsResponse read)
    {
        BinsRead = read;
        CallsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The column plotted along the run, or none (null), what was read of it let go.</summary>
    public void ShowPlotted(int? column)
    {
        if (Plotted != column)
        {
            Plotted = column;
            TrendRead = null;
            CallsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The plotted column along the run as read.</summary>
    public void ShowTrend(TrendResponse read)
    {
        TrendRead = read;
        CallsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Asks for calls of the Timeline's method it has not read.</summary>
    internal void Want(CallsArguments page) => CallsWanted?.Invoke(this, page);

    /// <summary>Asks for the run counted in <paramref name="bins"/> stretches, where that is not how it was last asked.</summary>
    internal void WantBins(int bins)
    {
        if (bins != Bins)
        {
            Bins = bins;
            BinsWanted?.Invoke(this, bins);
        }
    }

    internal void WantPlot(int? column) => PlotWanted?.Invoke(this, column);

    internal void WantTimelineOf(TimelineShows shows) => TimelineShowsWanted?.Invoke(this, shows);

    internal void WantMethodOf(DapMoment moment) => MethodOfMomentWanted?.Invoke(this, moment);

    /// <summary>Asks for moments the Timeline pane has not read.</summary>
    internal void Want(TimelineArguments window) => TimelineWanted?.Invoke(this, window);

    /// <summary>Why the Timeline lists no moment, as every action of a stop says it, the debugger's kind known once it
    /// has started: a program no run of which records, one started to record whose recorder did not load or had no room
    /// (<see cref="DebugSession.Unrecorded"/>), one started recording nothing, else that nothing is recorded before the stop.</summary>
    public Words TimelineEmpty() => NotLive()
        ?? (Chosen!.Session is { State: not DebugState.Starting, Recordable: { } unrecordable } ? unrecordable : null)
        ?? NotPaused()
        ?? Chosen.Session?.Unrecorded
        ?? (Chosen.Session is { RecordsFromStart: false } unrecorded ? unrecorded.StartedUnrecorded : null)
        ?? Refusals.NothingRecorded;

    /// <summary>What a timeline keeps and let go, plainly: how many moments led to the stop of how many recorded.</summary>
    internal static Words Said(TimelineResponse read)
    {
        Words kept = ToolWindowWords.MomentsLed(read.Total, read.Recorded);
        Words said = ToolWindowWords.TimelineSaid(read.Dropped > 0 ? ToolWindowWords.MomentsLetGo(kept, read.Dropped, read.MostMoments, Core.Sizes.Words(read.MostBytes)) : kept);
        if (read.LeftOut > 0)
        {
            said = ToolWindowWords.TimelineLeftOut(said, read.CallsASecond, read.LeftOut, Words.Verbatim(read.LeftOutMost ?? "?"));
        }
        if (read.LeftOutDeep > 0)
        {
            said = ToolWindowWords.TimelineLeftOutDeep(said, read.LeftOutDeep, read.DeepestFollowed);
        }
        return read.Unhooked > 0 ? ToolWindowWords.TimelineUnhooked(said, read.Unhooked, read.MostMethods) : said;
    }

    /// <summary>Shows Apply Hot Reload Changes while the session has Hot Reload, pressable while its program runs, with what
    /// waits for it (<see cref="ToolButtons.Waiting"/>).</summary>
    public void ShowHotReload(bool on, bool canApply, Words? waiting)
    {
        HotReloadShown = (on, canApply, waiting);
        ToolsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clears what the last folder's sessions left, as another opens: their tabs, their snapshots, and every console
    /// but the first, which is shown empty.</summary>
    public void Clear()
    {
        ShowFrames([], null, [], null);
        Tree.Show([]);
        ForgetSessions();
        Snapshots.Clear();
        ShowSnapshot(null);
        first.Input = null;
        first.Clear();
    }

    /// <summary>Lets the last debugger's tabs go, as another folder's debugger takes the window: every console but the first,
    /// which is shown, and the timeline read of one, its pane gone until asked for again.</summary>
    public void ForgetSessions()
    {
        ForgetTimeline();
        timelineAsked = false;
        // A session still ending as another folder's debugger takes the window ends where no tab hears it.
        foreach (DebugTab tab in Sessions)
        {
            tab.LetGoOfHooks();
        }
        Sessions.Clear();
        consoles.RemoveAll(c => c != first);
        ShowConsole(first);
    }

    /// <summary>The Evaluate field given an expression and the keys, the Debugger tab shown, once the view is built.</summary>
    public void FocusEvaluate(string text)
    {
        ShowTab(console: false);
        ChosePage();
        EvaluateText = text;
        EvaluateFocused?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether the chosen program's console is in sight, in the view as it stands in its window.</summary>
    public bool ConsoleInSight => IsConsoleShown && viewInSight;

    private bool viewInSight;

    /// <summary>The view came into its window, or left it.</summary>
    internal void SeenInWindow(bool seen)
    {
        viewInSight = seen;
        TabShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether the window's view has the keys.</summary>
    internal Func<bool> HasKeys { get; set; } = static () => false;

    /// <summary>Shows the console's tab, the memory's or the Debugger's; an attached agent's run or stop leaves the tab the
    /// person has the keys in.</summary>
    public void ShowTab(bool console, bool memory = false)
    {
        if (AgentAsks.Beside && HasKeys())
        {
            return;
        }
        chosenPage = false;
        IsConsoleShown = console && !memory;
        IsMemoryShown = memory;
        IsTelemetryShown = false;
        IsSnapshotsShown = false;
        TabShown?.Invoke(this, EventArgs.Empty);
    }

    public void ShowMemory() => ShowTab(console: false, memory: true);

    /// <summary>The person went to a page of the window by hand: the end of what is debugged leaves it (<see cref="ShowWritten"/>),
    /// until a stop or a start brings one of its own.</summary>
    public void ChosePage() => chosenPage = true;

    private bool chosenPage;

    /// <summary>With nothing debugged any more, brings the chosen program's console to the front where it wrote anything, as the
    /// Debugger page is then empty; not from a page the person went to, nor from a snapshot shown.</summary>
    public void ShowWritten()
    {
        if (!chosenPage && !IsConsoleShown && !IsMemoryShown && !IsTelemetryShown && !IsSnapshotsShown && ShownSnapshot is null && Console.Sink.HasWritten)
        {
            ShowTab(console: true);
        }
    }

    /// <summary>Shows the Telemetry tab, where the chosen program's run collects logs and traces.</summary>
    public void ShowTelemetry()
    {
        IsMemoryShown = false;
        IsConsoleShown = false;
        IsTelemetryShown = true;
        IsSnapshotsShown = false;
        TabShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows the Snapshots tab, the folder's snapshot points' captures.</summary>
    public void ShowSnapshots()
    {
        IsMemoryShown = false;
        IsConsoleShown = false;
        IsTelemetryShown = false;
        IsSnapshotsShown = true;
        TabShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows the Debugger tab with its Timeline pane, the chosen program's recorded moments, the keys in its list
    /// for a person.</summary>
    public void ShowTimelinePane(bool focus)
    {
        timelineAsked = true;
        ShowTab(console: false);
        ChosePage();
        if (focus)
        {
            TimelineFocused?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Keeps a snapshot, the newest first, the oldest past <see cref="MostSnapshots"/> let go.</summary>
    public void Keep(TakenSnapshot snapshot)
    {
        Snapshots.Insert(0, snapshot);
        while (Snapshots.Count > MostSnapshots)
        {
            Snapshots.RemoveAt(Snapshots.Count - 1);
        }
    }

    /// <summary>Has the frames and values show a snapshot as a past stop, or no snapshot (null), Variables saying which.</summary>
    public void ShowSnapshot(TakenSnapshot? snapshot)
    {
        if (ShownSnapshot != snapshot)
        {
            ShownSnapshot = snapshot;
            MovedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A run's dashboard came up, was kept or went: the Telemetry tab follows.</summary>
    public void TelemetryChanged() => TabShown?.Invoke(this, EventArgs.Empty);

    /// <summary>Says again the place each frame's row names, whose code an edit made while paused may have moved.</summary>
    public void ShowPlacesAgain() => PlacesMoved?.Invoke(this, EventArgs.Empty);

    /// <summary>Has Variables say <paramref name="said"/> over its rows, or nothing for null.</summary>
    public void SayMoved(Words? said)
    {
        if (Moved != said)
        {
            Moved = said;
            MovedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Has Variables say <paramref name="said"/> over the live stop's values (<see cref="Quiet"/>), or nothing for null.</summary>
    public void SayQuiet(Words? said)
    {
        if (Quiet != said)
        {
            Quiet = said;
            MovedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Has Step Back's tip say where it goes (<see cref="StepBackGoes"/>), or only what a step passes for null.</summary>
    public void SayStepBack(Words? goes)
    {
        if (StepBackGoes != goes)
        {
            StepBackGoes = goes;
            ToolsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal void ReadAgain() => ReadAgainRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The line (from one) a frame's row names: where its code is in the editor's lines.</summary>
    internal int LineOf(DapStackFrame frame) => PlaceOf?.Invoke(frame) is { } place ? place.Line + 1 : frame.Line;

    /// <summary>A frame's place as every row of the Debug window and its words name it (the frames, the Timeline's moments,
    /// calls and live stop, a snapshot, where the program goes on from): its file's name and the line its code is on now
    /// ("Shop.cs:50", <see cref="LineOf"/>); null for a frame without a file.</summary>
    internal string? PlaceShown(DapStackFrame frame) =>
        (frame.Source?.Name ?? (frame.Source?.Path is { } path ? System.IO.Path.GetFileName(path) : null)) is { Length: > 0 } file
            ? string.Create(CultureInfo.InvariantCulture, $"{file}:{LineOf(frame)}") : null;

    /// <summary>Where a frame stands as a sentence or a row says it: its place (<see cref="PlaceShown"/>), or its method for one
    /// without a file.</summary>
    internal Words PlaceOrName(DapStackFrame frame) => PlaceShown(frame) is { } place ? Words.Verbatim(place) : FrameRow.NameOf(frame);

    /// <summary>A stack as Copy Stack copies it, a frame a line: its method, then its file's path and the line its code is on
    /// now, in the person's words; a frame without a file by its method alone.</summary>
    internal string StackCopied(IEnumerable<DapStackFrame> frames) => string.Join('\n', frames.Select(f => f.Source?.Path is { } path
        ? ToolWindowWords.FrameCopied(Words.Verbatim(FrameRow.ModuleNameOf(f)), Words.Verbatim(path), Words.Verbatim(LineOf(f).ToString(CultureInfo.InvariantCulture))).Shown : FrameRow.ModuleNameOf(f)));

    internal void Request(string action) => ActionRequested?.Invoke(this, action);

    internal void ChooseThread(DapThread thread)
    {
        SelectedThread = thread;
        ThreadChosen?.Invoke(this, thread);
    }

    internal void ChooseFrame(DapStackFrame frame)
    {
        SelectedFrame = frame;
        FrameChosen?.Invoke(this, frame);
    }

    /// <summary>A frame gone to from its menu, the one chosen.</summary>
    internal void GoToFrame(DapStackFrame frame) => FrameChosen?.Invoke(this, frame);

    internal void Evaluate(string expression, bool watch) => EvaluateRequested?.Invoke(this, (expression, watch));

    internal void Unwatch(string expression) => WatchRemoved?.Invoke(this, expression);

    internal void SetValue(VariableNode node, string value) => SetValueRequested?.Invoke(this, (node, value));

    internal void RunWithThreads(VariableNode node) => RunWithThreadsRequested?.Invoke(this, node);

    internal void Pin(VariableNode node) => PinRequested?.Invoke(this, node);

    internal void Mark(VariableNode node) => MarkRequested?.Invoke(this, node);

    internal void ToggleDataBreakpoint(VariableNode node) => DataBreakpointRequested?.Invoke(this, node);

    internal void OpenText(VariableNode node) => TextOpened?.Invoke(this, node);

    /// <summary>Why a key on one of the window's rows does nothing, for the status bar.</summary>
    public event EventHandler<Words>? Refused;

    internal void Refuse(Words why) => Refused?.Invoke(this, why);


    internal void Choose(DebugTab tab) => SessionChosen?.Invoke(this, tab);

    internal void Choose(TakenSnapshot snapshot) => SnapshotChosen?.Invoke(this, snapshot);

    internal void Choose(DapMoment moment) => MomentChosen?.Invoke(this, moment);

    internal void BackToLive() => LiveStopRequested?.Invoke(this, EventArgs.Empty);

    internal void Close(DebugTab tab) => SessionClosed?.Invoke(this, tab);
}
