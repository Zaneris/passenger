using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Threading;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Languages;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Workspace.GDScript;

namespace Passenger.App.Debugging;

/// <summary>The debugger in the IDE: the breakpoints in the gutter, a session's stops shown where
/// they are (the execution line, the Debug window's frames and variables), the stepping actions, and
/// a value when the pointer rests on an expression while paused. Several programs may be debugged at once, a session and a
/// tab of the Debug window each: every breakpoint goes to each, and the window shows the chosen tab's, a stop in any program
/// choosing its tab. A UI-thread object.</summary>
public sealed partial class DebugController : IDisposable
{
    /// <summary>The words in the console of a program attached to, whose output goes where it always went.</summary>
    public static Words AttachedConsole => DebuggingWords.AttachedConsole;

    private readonly EditorArea editors;
    private readonly DebugModel view;
    private readonly List<string> watches = [];
    private readonly Dictionary<OpenDocument, EventHandler<DocumentChangedEventArgs>> following = [];

    /// <summary>Where the program stopped, at its built line: shown where that line's code now is.</summary>
    private (string Path, int Line)? executionPoint;

    /// <summary>The chosen session's built lines, from its start to its end: the files' edits since the build.</summary>
    private BuiltLines? lines => chosen?.Lines;

    /// <summary>The tab the Debug window shows, whose session the actions act on; null before the first session.</summary>
    private DebugTab? chosen;

    /// <summary>The last expression the person evaluated (not a watch), as it came out, and the stop it was evaluated at
    /// (<see cref="shown"/>): listed under the watches while that stop is shown, never evaluated again unasked.</summary>
    private (int Stop, VariableNode Row)? lastResult;

    /// <summary>The frame chosen at the stop shown: its variables are the view's, a hover evaluates in it where it is the live
    /// stop's (a <see cref="LiveFrame"/>), a past stop's read from what that holds (<see cref="TakenSnapshot.Read"/>). None while
    /// the program runs, so nothing asks of a frame the debugger has let go.</summary>
    private DapStackFrame? frame;

    /// <summary>The thread whose frames the live stop shows, the one stopped or one the person chose, and those frames; null until
    /// they are listed.</summary>
    private (int Id, IReadOnlyList<LiveFrame> Frames)? threadShown;

    /// <summary>The thread a step and Set Next Statement move: the one chosen in the Debug window at the live stop shown, else the
    /// one stopped, as over a past stop, from which the program goes on where it stopped.</summary>
    public int? ThreadChosen => ShownPast is null && threadShown is { } chosenThread ? chosenThread.Id : Session?.StoppedThread;

    /// <summary>The frames of <see cref="ThreadChosen"/>, once they are read.</summary>
    private IReadOnlyList<LiveFrame>? FramesChosen => ShownPast is null && threadShown is { } chosenThread ? chosenThread.Frames : Stop?.Frames;

    /// <summary>The thread the last step or resume was asked on, shown again where the debugger refused it.</summary>
    private int? askedOn;

    /// <summary>The exception the program stopped on, as the debugger read it, as the status bar says it and as plain text,
    /// and the frame it was thrown in, at whose line it is shown.</summary>
    private (ExceptionInfoResponse Info, Words Said, string Text, int FrameId)? stopException;

    /// <summary>Where the live stop's exception is shown under its line: its file and line (from zero), as the editor last
    /// showed the frame that threw it; null while none is.</summary>
    public ThrownAt? ExceptionAt { get; private set; }

    /// <summary>The live stop's exception came to be shown at its line, or went (null).</summary>
    public event EventHandler<ThrownAt?>? ExceptionShown;

    /// <summary>Why the exception the program stopped on could not be described, when it could not.</summary>
    private Words? undescribed;

    /// <summary>The thread the stop shown is on, by its name, where the program's main thread is another; null otherwise.</summary>
    private Words? stoppedOn;

    /// <summary>What a property breakpoint's stop changed and what changed it, as the inspector in the app said it.</summary>
    private Words? propertyChange;

    /// <summary>The failed binding XAML Binding Errors stopped at, as the inspector's call there has it, and the frame
    /// shown at the stop, where its words are written over the line.</summary>
    private BindingStop? bindingStop;
    private int? bindingFrame;

    /// <summary>The failed binding the program is paused at, once the stop is read; null otherwise.</summary>
    public BindingStop? BindingStop => Stop is not null ? bindingStop : null;

    /// <summary>The session whose stop's reading last ended, with which of its stops that was.</summary>
    private (DebugSession Session, int Stop)? read;

    /// <summary>A stop has been read as far as it will be: described and its frames listed (<see cref="Stop"/>), or its
    /// reading ended without, given up for what came next.</summary>
    public event EventHandler? StopRead;

    /// <summary>The exception a tab's program stopped at, as the debugger describes it, read as the stop is shown and before
    /// <see cref="StopRead"/>.</summary>
    public event EventHandler<ThrownStop>? ExceptionRead;

    /// <summary>Whether the stop the session is paused at now has been read as far as it will be (<see cref="StopRead"/>).</summary>
    public bool HasRead(DebugSession session) => Session == session && Stop is not null || read is ({ } of, int stop) && of == session && stop == session.Stops;

    /// <summary>Counts the stops shown and the runs between them, so what a stop's requests bring back once the program has
    /// gone on is dropped rather than shown over what is now true.</summary>
    private int shown;

    /// <summary>The stops (as <see cref="shown"/> counts them) whose frames and whose values the window lists, -1 for none:
    /// what lists an earlier stop goes a moment after the program goes on from it (<see cref="clearing"/>).</summary>
    private int framesListed = -1;
    private int valuesListed = -1;

    /// <summary>Cancelled as the stop shown goes (the program goes on, another tab is chosen, the folder is left), so what was
    /// read at it and still shows (a hover card's value) goes with it.</summary>
    private CancellationTokenSource stopShown = new();

    /// <summary>The chosen session's name, as the status bar names it ("Tests", a run configuration's).</summary>
    private string name => chosen?.Name ?? string.Empty;

    /// <summary>The data breakpoints whose refusal the status bar has said, so it says each once.</summary>
    private readonly HashSet<DataBreakpoint> refusalsTold = [];

    /// <summary>Clears the last stop's frames and values a moment after the program goes on: a step that stops again at once
    /// replaces them without the panes going blank between.</summary>
    private readonly Debounce clearing;

    /// <summary>Takes this debugger's handlers off the Debug window, which the next session's debugger has from then.</summary>
    private readonly Action letGo;

    private bool disposed;
    private bool ending;

    /// <summary>The program whose next attach is refused, and with what, a test's (<see cref="RefuseNextAttach"/>).</summary>
    private (string Name, string Why)? refusedAttach;

    /// <summary>The tabs this debugger placed that are still the Debug window's, whose hooks its end lets go of.</summary>
    private readonly HashSet<DebugTab> placed = [];

    /// <summary>A folder's debugger over the window's editors and Debug window, which it has until it is disposed.</summary>
    public DebugController(EditorArea editors, DebugModel view)
    {
        this.editors = editors;
        this.view = view;
        // The live stop's values marked where a step changed them; a snapshot's, read as the program ran on, never.
        view.Tree.Compared = row => Session is { State: DebugState.Paused } session && frame is LiveFrame at && ChangedSince(session, at, row);
        // The window's Debug tabs are this folder's from now: the last folder's, ended or ending, are let go.
        view.ForgetSessions();
        // The folder's snapshots are its own: another folder's go with it.
        view.Snapshots.Clear();
        view.ShowSnapshot(null);
        // What still lists an earlier stop goes: the program runs on, or the stop it came to has yet to read its own.
        clearing = new Debounce(TimeSpan.FromMilliseconds(100), () =>
        {
            if (view.ShownSnapshot is null)
            {
                bool paused = Session is { State: DebugState.Paused };
                if (!paused || framesListed != shown)
                {
                    ListFrames([], null, [], null);
                }
                if (!paused || valuesListed != shown)
                {
                    ListValues([]);
                }
            }
            return Task.CompletedTask;
        });
        Breakpoints.Changed += (_, path) => UpdateMarks(path);
        // Another program chosen, one ended or an apply done changes what waits for Apply Hot Reload Changes.
        StateChanged += (_, _) => FollowWaiting();
        TabsChanged += (_, _) => FollowWaiting();
        Breakpoints.Pins.Changed += (_, _) => IdeErrors.Observe(ShowPinsAsync());
        Breakpoints.ExceptionsChanged += (_, _) => view.ShowMuted(Breakpoints.Muted);
        EventHandler<string> asked = (_, action) => ActionRequested?.Invoke(this, action);
        EventHandler<DapStackFrame> framed = (_, chosen) => IdeErrors.Observe(ChooseFrame(chosen, navigate: true, resolve: true));
        EventHandler<DapThread> threaded = (_, thread) => IdeErrors.Observe(ChooseThread(thread.Id));
        EventHandler<(string Expression, bool Watch)> evaluated = (_, request) => IdeErrors.Observe(Evaluate(request.Expression, request.Watch));
        EventHandler<(VariableNode Node, string Value)> set = (_, request) => IdeErrors.Observe(SetValue(request.Node, request.Value));
        EventHandler<VariableNode> watchData = (_, node) => IdeErrors.Observe(ToggleDataBreakpointAsync(node));
        EventHandler<VariableNode> ranAgain = (_, node) => IdeErrors.Observe(RunWithThreadsAsync(node, view.Tree));
        EventHandler<VariableNode> pinned = (_, node) => PinRow(node);
        EventHandler<VariableNode> marked = (_, node) => IdeErrors.Observe(MarkAsync(node, null));
        EventHandler readAgain = (_, _) => IdeErrors.Observe(ShowVariables());
        EventHandler<VariableNode> textOpened = (_, node) => TextOpened?.Invoke(this, node.Value);
        EventHandler<DebugTab> tabChosen = (_, tab) => IdeErrors.Observe(ChooseAsync(tab));
        EventHandler<TakenSnapshot> snapshotChosen = (_, snapshot) => ShowSnapshot(snapshot);
        EventHandler<DapMoment> momentChosen = (_, moment) =>
        {
            if (Session is { State: DebugState.Paused } paused)
            {
                IdeErrors.Observe(ShowChosenMomentAsync(paused, moment));
            }
        };
        EventHandler liveAgain = (_, _) => IdeErrors.Observe(BackToLiveAsync());
        EventHandler<TimelineArguments> timelineAsked = (_, window) =>
        {
            if (Session is { State: DebugState.Paused, Engine: DebugEngine.Managed, HasRecorded: true } paused)
            {
                IdeErrors.Observe(ReadWindowAsync(paused, window));
            }
        };
        EventHandler<DebugTab> tabClosed = (_, tab) => IdeErrors.Observe(CloseTabAsync(tab));
        EventHandler<string> unwatched = (_, expression) =>
        {
            watches.Remove(expression);
            IdeErrors.Observe(ShowVariables());
        };
        EventHandler tabShown = (_, _) => SeeFailure();
        view.TabShown += tabShown;
        view.ActionRequested += asked;
        view.FrameChosen += framed;
        view.ThreadChosen += threaded;
        view.EvaluateRequested += evaluated;
        view.SetValueRequested += set;
        view.DataWatch = DataWatchAsync;
        view.PlaceOf = PlaceOf;
        view.DataBreakpointRequested += watchData;
        view.RunWithThreadsRequested += ranAgain;
        view.PinRequested += pinned;
        view.MarkRequested += marked;
        view.MarksWhyNot = () => Session is { } debugged ? debugged.MarksWhyNot : Refusals.NothingDebugged;
        view.WhenChanged = expression => IdeErrors.Observe(SaidWhenChangedAsync(expression));
        view.WhyNotWhenChanged = WhyNotWhenChanged;
        view.StepsInTimeWhyNot = action => action == AppActions.StepBack ? WhyNotStepBack() : WhyNotStepForward();
        view.DetachWhyNot = WhyNotDetach;
        view.RerunWhyNot = () => RerunWhyNot();
        view.Pinned = node => PinPlace() is { } place && node.Expression is { } expression && Breakpoints.Pins.At(place.Path, place.Line, expression) is not null;
        view.ReadAgainRequested += readAgain;
        view.TextOpened += textOpened;
        view.Refused += OnRefused;
        Breakpoints.DataChanged += (_, _) => TellRefusedData();
        view.WatchRemoved += unwatched;
        view.SessionChosen += tabChosen;
        view.SessionClosed += tabClosed;
        view.SnapshotChosen += snapshotChosen;
        view.MomentChosen += momentChosen;
        view.LiveStopRequested += liveAgain;
        view.TimelineWanted += timelineAsked;
        view.CallsWanted += OnCallsWanted;
        view.BinsWanted += OnBinsWanted;
        view.PlotWanted += OnPlotWanted;
        view.TimelineShowsWanted += OnTimelineShowsWanted;
        view.MethodOfMomentWanted += OnMethodOfMomentWanted;
        letGo = () =>
        {
            view.CallsWanted -= OnCallsWanted;
            view.BinsWanted -= OnBinsWanted;
            view.PlotWanted -= OnPlotWanted;
            view.TimelineShowsWanted -= OnTimelineShowsWanted;
            view.MethodOfMomentWanted -= OnMethodOfMomentWanted;
            view.SnapshotChosen -= snapshotChosen;
            view.MomentChosen -= momentChosen;
            view.LiveStopRequested -= liveAgain;
            view.TimelineWanted -= timelineAsked;
            view.SessionChosen -= tabChosen;
            view.SessionClosed -= tabClosed;
            view.TabShown -= tabShown;
            view.ActionRequested -= asked;
            view.FrameChosen -= framed;
            view.ThreadChosen -= threaded;
            view.EvaluateRequested -= evaluated;
            view.SetValueRequested -= set;
            view.DataBreakpointRequested -= watchData;
            view.RunWithThreadsRequested -= ranAgain;
            view.PinRequested -= pinned;
            view.MarkRequested -= marked;
            view.ReadAgainRequested -= readAgain;
            view.TextOpened -= textOpened;
            view.Refused -= OnRefused;
            view.WatchRemoved -= unwatched;
        };
        view.ShowMuted(Breakpoints.Muted);
    }

    /// <summary>Its folder left, the debugger lets go of the Debug window and the open files, its session ended first
    /// (<see cref="StopAsync"/> or <see cref="CloseAsync"/>): a late word from that session changes nothing shown.</summary>
    public void Dispose()
    {
        UiThread.Check();
        disposed = true;
        shown++;
        clearing.Stop();
        NextShown();
        letGo();
        foreach (DebugTab tab in view.Sessions)
        {
            StopFollowing(tab);
        }
        // The sessions the window's close leaves as they were are never heard to end.
        foreach (DebugTab tab in placed)
        {
            tab.LetGoOfHooks();
        }
        placed.Clear();
        foreach (RunningReload reload in running)
        {
            reload.Handlers?.Dispose();
            reload.Browser?.Dispose();
        }
        foreach (OpenDocument document in following.Keys.ToList())
        {
            Detach(document);
        }
    }

    public BreakpointStore Breakpoints { get; } = new();

    /// <summary>What a session's program has written (the chosen one's by default), as its console in the Debug window has it
    /// now, what is on its way to it taken in first.</summary>
    public TextSnapshot Output(DebugSession? session = null)
    {
        OutputView console = ConsoleOf(session);
        console.Flush();
        return console.Document.Snapshot;
    }

    /// <summary>What a session's program has written as an agent reads it, the IDE's own lines in English
    /// (<see cref="OutputView.ForAgents"/>).</summary>
    public TextSnapshot OutputForAgents(DebugSession? session = null) => ConsoleOf(session).ForAgents();

    /// <summary>The console of a session's tab, the chosen one's by default.</summary>
    private OutputView ConsoleOf(DebugSession? session) => (session is null ? chosen : TabOf(session))?.Console ?? view.Console;

    /// <summary>The chosen tab's session, which the window shows and its actions act on.</summary>
    public DebugSession? Session => chosen?.Session;

    /// <summary>Whether any program is being debugged.</summary>
    public bool IsDebugging => view.Sessions.Any(t => t.IsLive && t.Session is not null);

    /// <summary>The programs debugged, each with its tab in the Debug window, in the order they started.</summary>
    public IReadOnlyList<DebugTab> Tabs => view.Sessions;

    /// <summary>The folder's snapshots, the newest first.</summary>
    public IReadOnlyList<TakenSnapshot> Snapshots => view.Snapshots;

    /// <summary>The tab the Debug window shows.</summary>
    public DebugTab? Chosen => chosen;

    /// <summary>The session of the tab a program's name gives (a run configuration's), the last started for it.</summary>
    public DebugSession? SessionNamed(string name) => view.Sessions.FirstOrDefault(t => t.Name == name)?.Session;

    /// <summary>The tab a session is in, while it has one.</summary>
    public DebugTab? TabOf(DebugSession session) => view.Sessions.FirstOrDefault(t => t.Session == session);

    /// <summary>The live session debugging a program by its process id: one of this machine's, or with
    /// <paramref name="container"/> that container's by its id there; null when none debugs it. Its state says whether it
    /// holds the program paused.</summary>
    public DebugSession? Debugging(int processId, string? container = null) =>
        view.Sessions.Where(t => t.IsLive).Select(t => t.Session).FirstOrDefault(s => s is { ProcessStarted: { IsCompletedSuccessfully: true } started }
            && started.Result == processId && (container is null ? s.IsLocal : s.Elsewhere && s.Place?.Where == container));

    /// <summary>The session debugging an inspected app, while its tab is there; null for an app Run or Profile started.</summary>
    public DebugSession? SessionOf(LiveApp app) => view.Sessions.FirstOrDefault(t => t.App == app)?.Session;

    /// <summary>The live session debugging the process with this id on this machine, or null.</summary>
    public DebugSession? SessionOfProcess(int? process) => process is int id
        ? view.Sessions.FirstOrDefault(t => t.IsLive && t.Session is { IsLocal: true, ProcessStarted: { IsCompletedSuccessfully: true } started } && started.Result == id)?.Session
        : null;

    /// <summary>The apps of the tabs there are, each with its tab, in their order.</summary>
    public IEnumerable<(DebugTab Tab, LiveApp App)> Apps => view.Sessions.Where(t => t.App is not null).Select(t => (t, t.App!));

    /// <summary>The stop the program is paused at as the controller has read it (the stopped thread's frames, the exception
    /// it stopped on described), which the Debug window shows; null while it runs, before the stop is read, and after.</summary>
    public DebugStop? Stop { get; private set; }

    /// <summary>The chosen session's state in the words the status bar is told as it changes (debugging, paused and on what,
    /// running, ended and how), and how many programs are debugged and which are paused when there are several; null with
    /// no session.</summary>
    public Words? Summary => chosen is { Session: not null } tab ? Told(tab) : null;

    /// <summary>A session's state as <see cref="Summary"/> words it, its tab chosen or not.</summary>
    public Words? SummaryOf(DebugSession session) => TabOf(session) is { } tab ? Told(tab) : null;

    /// <summary>A toolbar button of the Debug window: an app action for the window to run.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Why the Debug window's Rerun can't start the program it shows again, as its button greys.</summary>
    public Func<Words?> RerunWhyNot { get; set; } = () => null;

    /// <summary>Something for the status bar.</summary>
    public event EventHandler<Words>? Message;

    /// <summary>A place to show: a stop, or a frame chosen.</summary>
    public event EventHandler<(string Path, TextPosition Position)>? Navigate;

    /// <summary>An EF Core query's SQL read in Variables or the hover card, to open whole in a read-only editor tab.</summary>
    public event EventHandler<string>? TextOpened;

    private void OnRefused(object? sender, Words why) => Message?.Invoke(this, why);

    /// <summary>View Memory on a row of a card: the address to open in the Debug window's Memory tab, and the row's expression.</summary>
    public event EventHandler<(string Address, string? Expression)>? MemoryAsked;

    /// <summary>Quick Evaluate Expression's value, read for the editor's card at an offset of the file shown.</summary>
    public event EventHandler<(int Offset, CSharp.DebuggerHover Value)>? QuickValueRead;

    /// <summary>The session started, stopped, ran on or ended.</summary>
    public event EventHandler? StateChanged;

    /// <summary>A session's program came to a stop of its own (a breakpoint, an exception, a step's end, a pause), once each
    /// stop, its tab chosen or not.</summary>
    public event EventHandler<DebugSession>? Stopped;

    /// <summary>Another tab is chosen, or none is, or a tab came or went: what follows the chosen tab's app looks again.</summary>
    public event EventHandler? TabsChanged;
    /// <summary>The native tab chosen in the Debug window changed.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Starts a program the debugger asks for in a tab of the Terminal window named for the session (the window's
    /// own), for a configuration that uses the terminal; without it such a program runs in the Console.</summary>
    public Func<Run.LaunchPlan, RunInTerminalArguments, Task<Run.TerminalRun>>? RunInTerminal { get; init; }

    /// <summary>The folder open, which the Debug console names its files from.</summary>
    public string? Folder { get; init; }

    /// <summary>The folders whose source the user writes, the open folder and the projects lent beside it, whose modules the
    /// debugger takes for the user's code however they were built (a Release build's compiled unoptimized as it loads).</summary>
    public Func<IReadOnlyList<string>> Own { get; init; } = () => [];

    /// <summary>The user's code in the program a plan starts: the plan's own where it names it (a Unity player's), a Godot
    /// game's or editor's as every Godot game's is taken (<see cref="OwnOfGodot"/>), else the folders' own.</summary>
    public OwnCode OwnOf(Run.LaunchPlan plan) => plan.Own ?? (plan.Godot is { } project ? OwnOfGodot(project) : new OwnCode(Own()));

    /// <summary>The user's code in a game of the Godot project at <paramref name="project"/>, however it is debugged
    /// (<see cref="Godot.GodotDebugging.OwnIn"/>).</summary>
    public OwnCode OwnOfGodot(string project) => Godot.GodotDebugging.OwnIn(Own(), project);

    /// <summary>The C# language server whose Edit and Continue computes Hot Reload's updates, when it runs.</summary>
    public Func<Lsp.RoslynSession?> Server { get; init; } = () => null;

    /// <summary>The C# language server's document of an open file, where it has one.</summary>
    public Func<OpenDocument, Lsp.LspDocument?> ServerOf { get; init; } = _ => null;

    /// <summary>The workspace the language server reads the code as, the folder's with its build configuration, against
    /// which Hot Reload checks each program's build (<see cref="HotReload.Builds"/>).</summary>
    public Func<Passenger.Workspace.WorkspaceModel?> Reads { get; init; } = () => null;

    /// <summary>Whether a launch is debugged with Hot Reload (Settings' Hot Reload while debugging): its code may change
    /// as it runs, and edits made while it is paused are applied as it goes on.</summary>
    public Func<bool> HotReloadOn { get; init; } = () => false;

    /// <summary>Where the debugger's hosts for programs of another processor come from: the window's.</summary>
    public Func<DebuggerHosts> Hosts { get; init; } = () => DebuggerHosts.Default(Updates.ReleaseFeed.Default);

    /// <summary>The debugger's host for a program that runs as <paramref name="runsAs"/>, where that is another processor than
    /// Passenger's (<see cref="DebuggerHosts.Wanted"/>): its folder as it stands, else downloaded now
    /// (<see cref="DebuggerHosts.FolderAsync"/>), <paramref name="work"/> saying each stage (else the status bar) and its own
    /// said again after, <paramref name="stop"/> ending it; neither for any other program, and why in
    /// <see cref="Refusals"/>' words where it could not be had.</summary>
    public async Task<(string? Host, Words? Why)> HostAsync(Architecture? runsAs, Working? work, CancellationToken stop)
    {
        UiThread.Check();
        if (DebuggerHosts.Wanted(runsAs) is not { } processor)
        {
            return (null, null);
        }
        if (DebuggerHosts.WhyNone(processor) is { } none)
        {
            return (null, none);
        }
        DebuggerHosts hosts = Hosts();
        if (hosts.Here(processor) is { } here)
        {
            return (here, null);
        }
        Words? stage = work?.Stage;
        bool done = false;
        Action<Words> say = UiThread.Marshal<Words>(line =>
        {
            // A stage the download posted that lands once it is over is no longer the work's.
            if (done)
            {
                return;
            }
            if (work is null)
            {
                Message?.Invoke(this, line);
            }
            else
            {
                work.Say(line);
            }
            // What comes and how much of it stays to be read where the program's output will stand, its percentage in the status bar alone.
            if (Updates.ReleaseAssets.IsSized(line) && !disposed && !view.Sessions.Any(t => t.IsLive))
            {
                (chosen?.Console ?? view.FirstConsole).Say(line);
            }
        });
        try
        {
            return (await BackgroundWork.Run(() => hosts.FolderAsync(processor, say, stop), stop), null);
        }
        catch (Updates.ReleaseAssetException failed)
        {
            return (null, Refusals.DebuggerHostMissing(processor, failed.Why));
        }
        finally
        {
            done = true;
            if (stage is not null && work is { HasEnded: false })
            {
                work.Say(stage);
            }
        }
    }

    /// <summary>The debugger's host for a program of another processor, had as <see cref="HostAsync"/> has it for a start
    /// already under way, which Stop ends once it is had: one that could not be had fails the start, saying why.</summary>
    private async Task<string?> HostOrFailAsync(Architecture? runsAs, Working? work)
    {
        (string? host, Words? why) = await HostAsync(runsAs, work, CancellationToken.None);
        return why is null ? host : throw new RefusedException(why);
    }

    /// <summary>The chosen session's Hot Reload, while it has one.</summary>
    public HotReload? HotReload => Reloaded is { HotReload: { } reload, IsLive: true, Session: not null } ? reload : null;

    /// <summary>How many files hold edits Apply Hot Reload Changes has yet to apply: the chosen program's debugged with Hot
    /// Reload, and those of the programs run with it through the debugger.</summary>
    public int FilesWaiting => (HotReload?.Waiting ?? []).Concat(Reloaded is { IsLive: true, App.Xaml: { } xaml } ? xaml.Files : [])
        .Concat(running.SelectMany(r => r.Reload.Waiting.Concat(r.App?.Xaml?.Files ?? []))).Distinct(PathNames.Comparer).Count();

    /// <summary>Why the chosen program's edits still wait after an apply; null where none was asked for since the last edit.</summary>
    public Words? WhyWaiting => HotReload?.WhyWaiting ?? (Reloaded is { IsLive: true, App.Xaml: { } xaml } ? xaml.WhyWaiting : null);

    /// <summary>The files whose old code the pages of those programs go on running in the browser until a restart
    /// (<see cref="HotReload.KeptInBrowser"/>).</summary>
    public IReadOnlyList<string> KeptInBrowser =>
        [.. (HotReload?.KeptInBrowser ?? []).Concat(running.SelectMany(r => r.Reload.KeptInBrowser)).Distinct(StringComparer.Ordinal)];

    /// <summary>Edits began or stopped waiting for Apply Hot Reload Changes, or for a restart in the browser, their files changed
    /// in number (<see cref="FilesWaiting"/>, <see cref="KeptInBrowser"/>), or why they wait did.</summary>
    public event EventHandler? WaitingChanged;

    /// <summary>How many files <see cref="WaitingChanged"/> last told of, waiting for an apply and for a restart, and why.</summary>
    private (int Apply, int Restart, string? Why) waitingTold;

    /// <summary>Tells <see cref="WaitingChanged"/> where the files holding edits to apply are more or fewer than it last told, or
    /// wait for something else; asked too as a XAML file is edited.</summary>
    internal void FollowWaiting()
    {
        (int, int, string?) waiting = (FilesWaiting, KeptInBrowser.Count, WhyWaiting?.English);
        if (waiting != waitingTold)
        {
            waitingTold = waiting;
            WaitingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The tab Hot Reload's changes go to: the chosen one, or the one it is the companion of (a Godot game's C#, whose
    /// GDScript tab is chosen).</summary>
    private DebugTab? Reloaded => chosen is { Companion: { IsLive: true } of } ? of : chosen;

    /// <summary>The edits followed for programs built and not yet debugged (<see cref="Building"/>).</summary>
    private readonly List<BuiltEdits> building = [];

    /// <summary>Begins following the edits made from now for a program whose build reads the files now: its built lines, and
    /// with <paramref name="hotReload"/> its Hot Reload, which the launch or attach given them takes, so an edit made while
    /// the program is built, brought up or attached to is one Apply Changes applies. Let go if no session takes them.</summary>
    public BuiltEdits Building(bool hotReload)
    {
        UiThread.Check();
        BuiltLines lines = new(path => CSharp.ServerPlaces.TextOf(editors, path));
        return Followed(lines, hotReload ? new HotReload(lines, Server, editors, Reads) : null);
    }

    /// <summary>Begins following the edits for a program restarted on the build a live session's program (by its name) was
    /// started from: the build's lines as they stand now and, with <paramref name="hotReload"/>, the session's texts from
    /// before its edits, every edit since the build one Apply applies again, as the program restarted runs none Hot Reload
    /// gave the last. Null with no such session; let go if no session takes them.</summary>
    public BuiltEdits? Carried(string name, bool hotReload)
    {
        UiThread.Check();
        (BuiltLines? lines, HotReload? reload) = view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive) is { Lines: { } shown } tab ? (shown, tab.HotReload)
            : running.FirstOrDefault(r => r.Name == name) is { } quiet ? (quiet.Lines, quiet.Reload) : (null, null);
        if (lines is null)
        {
            return null;
        }
        BuiltLines carried = lines.FromBuild();
        return Followed(carried, hotReload ? reload?.Carried(carried) ?? new HotReload(carried, Server, editors, Reads) : null);
    }

    /// <summary>Begins following the edits made from now for every program a build reading the files now builds, started
    /// later as asked (an AppHost's services): each session attached to one takes its own copy (<see cref="Copied"/>), none
    /// of Roslyn's begun meanwhile. Let go once none of its programs is left to start.</summary>
    public BuiltEdits Kept()
    {
        UiThread.Check();
        BuiltLines lines = new(path => CSharp.ServerPlaces.TextOf(editors, path));
        return Followed(lines, HotReload.Kept(lines, Server, editors, Reads));
    }

    /// <summary>The edits <paramref name="kept"/> for a build's programs, for one of them: its built lines and Hot Reload's
    /// texts from before the edits, every edit since the build one to apply, followed apart from now on. Let go if no
    /// session takes them.</summary>
    public BuiltEdits Copied(BuiltEdits kept)
    {
        UiThread.Check();
        BuiltLines lines = kept.Lines.FromBuild();
        return Followed(lines, kept.Reload?.Carried(lines));
    }

    /// <summary>Whether Hot Reload has changed the code of a session's program (debugged in a tab, or run quietly with it):
    /// its runtime then lets no debugger go, Detach leaving it held for good, nor takes another.</summary>
    public bool HotReloadChanged(DebugSession session) =>
        view.Sessions.Any(t => t.Session == session && t.HotReload is { Updated: true }) || running.Any(r => r.Session == session && r.Reload.Updated);

    /// <summary>The live tabs of programs the debugger attached to whose code Hot Reload has changed, which the folder's end
    /// and the IDE's close stop rather than let go (<see cref="HotReloadChanged"/>).</summary>
    public IEnumerable<DebugTab> AttachedChanged => view.Sessions.Where(t => t.IsLive && t.Session is { Attached: true } attached && HotReloadChanged(attached));

    /// <summary>Why a program Hot Reload changed is not let go (Detach, its tab's close): its runtime would hold it for good.</summary>
    public static Words LetsNoDebuggerGo(Words name) => DebuggingWords.CannotLetGo(name);

    private BuiltEdits Followed(BuiltLines lines, HotReload? reload)
    {
        BuiltEdits edits = new(lines, reload, done => building.Remove(done));
        building.Add(edits);
        return edits;
    }

    private HotReload? hotReload => Reloaded?.HotReload;

    /// <summary>What the last Apply Changes came to, until the next.</summary>
    public HotReloadOutcome? LastApplied { get; private set; }

    /// <summary>An Apply Changes ended: the window shows its problems and says it.</summary>
    public event EventHandler<HotReloadOutcome>? Applied;

    /// <summary>Restarts the program for edits Hot Reload cannot apply, as Settings says (or asks); true once it restarts,
    /// so a resume that applied first does not go on. The window's.</summary>
    public Func<HotReloadOutcome, Task<bool>> RestartFor { get; set; } = _ => Task.FromResult(false);

    /// <summary>The Apply Changes under way, which another waits for: one at a time.</summary>
    private Task<Applying>? applying;

    /// <summary>Why Apply Changes cannot run: nothing debugged, a session without Hot Reload, or one that stopped taking
    /// changes; none while its app's XAML has edits, which need no Edit and Continue.</summary>
    public Words? WhyNotApply() => NotLive()
        ?? (Reloaded!.Session!.State == DebugState.Starting ? StillStarting
        : Reloaded.App?.Xaml is { Changed: true } ? null
        : Reloaded.Session.Engine == DebugEngine.WebAssembly ? BrowserReload
        : hotReload is null ? (Reloaded.Session.Engine == DebugEngine.GDScript ? ReloadedAsSaved ?? LaunchedWithout
            : Reloaded.Session.Attached ? DebuggingWords.HotReloadNotAttached
            : LaunchedWithout)
        : hotReload.WhyNot);

    /// <summary>Why a program launched with Settings' Hot Reload while debugging off takes no changes.</summary>
    private static Words LaunchedWithout => DebuggingWords.LaunchedWithoutHotReload(SettingsDialog.PlaceOf(SettingsDialog.HotReloadPage));

    /// <summary>Whether the Godot game a GDScript session debugs reloads each of its scripts as it is saved (its start took
    /// Hot Reload): the window's games answer.</summary>
    public Func<DebugSession, bool> ReloadsScripts { get; init; } = _ => false;

    /// <summary>What Apply Changes says of the chosen game's GDScript session where Godot reloads each script as it is saved:
    /// there is nothing else to apply. Null for any other session, or one whose game takes no saved script.</summary>
    public Words? ReloadedAsSaved => NotLive() is null && Reloaded is { HotReload: null, Session: { Engine: DebugEngine.GDScript } scripts } tab && ReloadsScripts(scripts)
        ? ScriptsReloadAsSaved(tab.Name) : null;

    /// <summary>What Apply Changes says of a game whose GDScript Godot reloads as each file is saved.</summary>
    public static Words ScriptsReloadAsSaved(string name) => DebuggingWords.ScriptsReloadAsSaved(name);

    /// <summary>Why the debugger in the browser applies no Hot Reload changes.</summary>
    public static Words BrowserReload => DebuggingWords.BrowserReload;

    /// <summary>Apply Hot Reload Changes to the chosen program debugged with Hot Reload and its group, restarting none.</summary>
    public async Task<HotReloadOutcome> ApplyChangesAsync() => (await ApplyAsync(Debugged(), null)).Outcome;

    /// <summary>The window's restart for edits Hot Reload cannot apply: as Settings say, or asked
    /// (<see cref="RestartFor"/>, <see cref="RestartRunningFor"/>).</summary>
    public HotReloadRestart SettingsRestart => (outcome, running) => running ? RestartRunningFor(outcome) : RestartFor(outcome);

    /// <summary>The chosen program debugged with Hot Reload, then the others of its group (a container run's services debugged
    /// together), which take its edits with it; none when Apply Changes cannot run on it.</summary>
    private List<IHotReloadTarget> Debugged() => WhyNotApply() is null && Reloaded is { } applied
        ? [applied, .. view.Sessions.Where(t => t != applied && applied.Group is { } group && t.Group == group
            && t is { IsLive: true, HotReload.WhyNot: null, Session: not null })]
        : [];

    /// <summary>A restart for edits Hot Reload cannot apply to the program of <paramref name="applied"/>'s tab, made as
    /// <paramref name="restart"/> says, the tab chosen again first should another program's stop have taken the window
    /// meanwhile (the restart acts on the chosen), while it is still debugged and its folder open; declined, those edits are
    /// not asked about again until the next edit.</summary>
    private async Task<bool> RestartAsked(HotReloadOutcome outcome, DebugTab? applied, HotReloadRestart restart)
    {
        if (applied is null || !applied.IsLive || disposed || ending || !view.Sessions.Contains(applied))
        {
            return false;
        }
        await ChooseAsync(applied);
        if (applied == chosen && applied.IsLive && !disposed && !ending && await restart(outcome, false))
        {
            return true;
        }
        applied.HotReload?.RestartDeclined();
        FollowWaiting();
        return false;
    }

    /// <summary>Restarts the programs whose pages keep old code in the browser (<see cref="KeptInBrowser"/>), so both halves
    /// run the edits: a run's services together, then each tab's program, made as <paramref name="restart"/> says. True once
    /// one is restarted.</summary>
    public async Task<bool> RestartForBrowserAsync(HotReloadRestart restart)
    {
        UiThread.Check();
        List<RunningReload> services = [.. running.Where(r => r.Reload.KeptInBrowser.Count > 0)];
        List<DebugTab> tabs = [.. view.Sessions.Where(t => t is { IsLive: true, HotReload.KeptInBrowser.Count: > 0 })];
        bool restarted = services.Count > 0 && await restart(Old(services.SelectMany(s => s.Reload.KeptInBrowser)) with { Restart = [.. services.Select(s => s.Name)] }, true);
        foreach (DebugTab tab in tabs)
        {
            restarted |= tab.HotReload is { } reload && await RestartAsked(Old(reload.KeptInBrowser), tab, restart);
        }
        return restarted;

        static HotReloadOutcome Old(IEnumerable<string> files)
        {
            List<string> kept = [.. files.Distinct(StringComparer.Ordinal)];
            return new HotReloadOutcome(HotReloadResult.RestartNeeded, Words.Verbatim(string.Join(", ", kept.Select(Path.GetFileName)))) { Files = kept, KeptInBrowser = kept };
        }
    }

    /// <summary>Apply Hot Reload Changes to <paramref name="targets"/>, the one path every apply takes (a save's, the action's,
    /// an agent's, a resume's): one at a time, so one asked while another is under way waits for it and then applies only
    /// what still has edits, sending no program a second update for the same edits. Each target's console says what its
    /// apply came to; those that need a restart for their edits are restarted as <paramref name="restart"/> says (none when
    /// null). Answers what they came to, said as one; <paramref name="xamlOnly"/>, of their apps' XAML alone.</summary>
    internal async Task<HotReloadApplied> ApplyAsync(IReadOnlyList<IHotReloadTarget> targets, HotReloadRestart? restart, bool xamlOnly = false,
        HotReloadAsk asked = HotReloadAsk.Pressed)
    {
        UiThread.Check();
        Applying? before = null;
        while (applying is { } under)
        {
            before = await under;
        }
        if (before is not null)
        {
            targets = [.. targets.Where(target => (!xamlOnly && target.HotReload is { Changed: true }) || target is DebugTab { App.Xaml.Changed: true } or RunningReload { App.Xaml.Changed: true })];
            if (targets.Count == 0)
            {
                return new HotReloadApplied(before.Outcome, false);
            }
        }
        Task<Applying> mine = ApplyOnceAsync(targets, xamlOnly, asked);
        applying = mine;
        Applying done;
        try
        {
            done = await mine;
        }
        finally
        {
            if (applying == mine)
            {
                applying = null;
            }
        }
        if (restart is null)
        {
            return new HotReloadApplied(done.Outcome, false);
        }
        bool restarted = done.Services is { Result: HotReloadResult.RestartNeeded } rude && await RestartRunningAsked(rude, restart);
        if (done.Program is { Result: HotReloadResult.RestartNeeded } edit)
        {
            restarted |= await RestartAsked(edit, done.Tab, restart);
        }
        return new HotReloadApplied(done.Outcome, restarted);
    }

    /// <summary>What an apply came to: said as one, and apart for the run's services and the tab's program, each restarted
    /// as its own.</summary>
    private sealed record Applying(HotReloadOutcome Outcome, HotReloadOutcome? Services, DebugTab? Tab, HotReloadOutcome? Program);

    private async Task<Applying> ApplyOnceAsync(IReadOnlyList<IHotReloadTarget> targets, bool xamlOnly, HotReloadAsk asked)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (targets.Count == 0)
        {
            HotReloadOutcome refused = new(HotReloadResult.Failed, WhyNotApply() ?? Refusals.NothingDebugged);
            Message?.Invoke(this, refused.Said);
            return new Applying(refused, null, null, null);
        }
        if (asked == HotReloadAsk.Pressed)
        {
            Message?.Invoke(this, DebuggingWords.ApplyingHotReload);
        }
        List<(IHotReloadTarget Target, DebugSession? Session, HotReloadOutcome Outcome)> each = [];
        List<(DebugTab Tab, DebugSession? Session, HotReloadOutcome Outcome)> tabs;
        bool marked = false;
        try
        {
            foreach (IHotReloadTarget target in targets)
            {
                DebugSession? session = (target as DebugTab)?.Session;
                each.Add((target, session, await HeldByStopsAsync(target, ApplyTargetAsync(target, xamlOnly)) with { Asked = asked }));
            }
            tabs = [.. each.Where(e => !e.Target.Quiet).Select(e => ((DebugTab)e.Target, e.Session, e.Outcome))];
            foreach ((DebugTab tab, DebugSession? session, HotReloadOutcome its) in tabs)
            {
                marked |= await TakenAsync(tab, session, its);
            }
        }
        finally
        {
            foreach (IHotReloadTarget target in targets)
            {
                target.HotReload?.Over();
            }
        }
        List<(IHotReloadTarget Target, HotReloadOutcome Outcome)> quiet = [.. each.Where(e => e.Target.Quiet).Select(e => (e.Target, e.Outcome))];
        if (marked)
        {
            UpdateAllMarks();
        }
        HotReloadOutcome? services = quiet.Count > 0 ? Together([.. quiet.Select(q => (q.Target.Name, q.Outcome))]) : null;
        HotReloadOutcome? program = tabs is [var lone] ? lone.Outcome : tabs.Count > 0 ? Together([.. tabs.Select(t => (t.Tab.Name, t.Outcome))]) : null;
        HotReloadOutcome outcome = services is { } both && program is { } and
            ? Together([(DebuggingWords.RunsServices, both), (tabs[0].Tab.Name, and)])
            : services ?? program!;
        outcome = outcome with { Asked = asked };
        foreach ((IHotReloadTarget target, HotReloadOutcome its) in quiet)
        {
            if (its.IsSaid)
            {
                target.Say(DebuggingWords.HotReloadSaid(its.Said), Unapplied(its));
            }
            if (its.Code is { Result: HotReloadResult.Applied, HandlersTold: false } && target is RunningReload run)
            {
                ToldHandlers(run, its.Code);
            }
        }
        // The program applied to is its own tab's, whichever is chosen now; one ended or restarted meanwhile is told nothing.
        DebugTab? applied = tabs.Count > 0 ? tabs[0].Tab : null;
        bool gone = applied is not null && (disposed || applied.Session != tabs[0].Session || !applied.IsLive);
        if (applied is IHotReloadTarget own && program is { } said && !gone && (said with { Asked = asked }).IsSaid)
        {
            own.Say(DebuggingWords.HotReloadSaid(said.Said), Unapplied(said));
            if (said.KeptInBrowser.Count > 0)
            {
                applied.Console.LinkSaid(DebuggingWords.HotReloadSaid(said.Said), DebuggingWords.RestartLink, new RestartLink());
            }
        }
        if (!gone || quiet.Count > 0)
        {
            LastApplied = outcome;
            if (outcome.IsSaid)
            {
                Message?.Invoke(this, outcome.Said);
            }
            Applied?.Invoke(this, outcome);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        FollowWaiting();
        return new Applying(outcome, services, applied, program);

        static bool Unapplied(HotReloadOutcome its) => its.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply);
    }

    /// <summary>A target's apply, said once to wait for its program where the program stops while its app is to say what the
    /// changes came to: the app says it only once the program goes on, the wait counting only its running time
    /// (<see cref="LiveTree.LiveApp.Held"/>).</summary>
    private async Task<HotReloadOutcome> HeldByStopsAsync(IHotReloadTarget target, Task<HotReloadOutcome> apply)
    {
        if ((target as DebugTab)?.App is not { } app || apply.IsCompleted)
        {
            return await apply;
        }
        bool said = false;
        void Held(object? sender, EventArgs e)
        {
            if (!said && !apply.IsCompleted)
            {
                said = true;
                Words held = HeldApply(target.Name);
                target.Say(held, false);
                Message?.Invoke(this, held);
            }
        }
        app.AnswerHeld += Held;
        try
        {
            return await apply;
        }
        finally
        {
            app.AnswerHeld -= Held;
        }
    }

    /// <summary>What an apply says as its program stops before it is through.</summary>
    public static Words HeldApply(string name) => DebuggingWords.HeldApply(name);

    /// <summary>A program's edits applied: its C# first (with edits of its own, or nothing else to apply), so a handler or field
    /// its XAML names is there, then its app's XAML (<see cref="LiveTree.XamlHotReload"/>); a .NET MAUI app's in one.</summary>
    private async Task<HotReloadOutcome> ApplyTargetAsync(IHotReloadTarget target, bool xamlOnly)
    {
        LiveTree.XamlHotReload? xaml = (target as DebugTab)?.App?.Xaml ?? (target as RunningReload)?.App?.Xaml;
        if (xaml is { ThroughCode: true } generated && target.HotReload is { } withCode)
        {
            return await ApplyGeneratedAsync(target, generated, withCode);
        }
        xaml = xaml is { Changed: true } ? xaml : null;
        HotReloadOutcome? code = !xamlOnly && target.HotReload is { } reload && (xaml is null || (reload.Changed && reload.WhyNot is null))
            ? await reload.ApplyAsync()
            : null;
        HotReloadOutcome? markup = xaml is null ? null : await xaml.ApplyAsync(paused: (target as DebugTab)?.Session?.State == DebugState.Paused);
        return HotReloadOutcome.Both(code, markup) ?? new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.NotDebuggedWithHotReload(target.Name));
    }

    /// <summary>A .NET MAUI app's edits applied, its XAML with its C# in one update (MAUI's source generator writes the XAML's
    /// code), its update handlers told as it lands, so MAUI's patches the open pages, which its inspector then says; a
    /// debugged app's XAML breakpoints bound in the update's code first, so one in what the patch makes or sets stops there.</summary>
    private async Task<HotReloadOutcome> ApplyGeneratedAsync(IHotReloadTarget target, LiveTree.XamlHotReload xaml, HotReload reload)
    {
        bool paused = (target as DebugTab)?.Session?.State == DebugState.Paused;
        int? heard = xaml.Changed && !paused ? await xaml.UpdatesHeardAsync() : null;
        IReadOnlyList<Passenger.Roslyn.Extension.HotReloadMarkup> markup = xaml.Markup(paused);
        HotReloadOutcome code = await reload.ApplyAsync(markup);
        if (code.Result == HotReloadResult.Applied && !paused && target is DebugTab { Session: { MauiXaml: not null } debugged } taking && code.Generated.Count > 0)
        {
            await XamlCodeTakenAsync(taking, debugged, code.Generated);
        }
        if (code.Result == HotReloadResult.Applied && code.Modules.Count > 0)
        {
            if (target is RunningReload run)
            {
                ToldHandlers(run, code);
            }
            else if (target is DebugTab { Session: { } session } tab)
            {
                ToldHandlers(tab, session, code);
            }
            code = code with { HandlersTold = true };
        }
        return HotReloadOutcome.Both(code, await xaml.UpdatedAsync(code, markup, heard, paused)) ?? code;
    }

    /// <summary>A debugged .NET MAUI app took an update carrying the code MAUI's generator wrote of its XAML files
    /// (<paramref name="generated"/>): the session reads its pages from that code, the files' lines as the update was made of
    /// them are the program's from now, and their breakpoints are bound again in it.</summary>
    private static async Task XamlCodeTakenAsync(DebugTab tab, DebugSession session, IReadOnlyList<(string Markup, string Document, string Text)> generated)
    {
        (Task<MauiXamlCode> Code, Func<string, TextSnapshot?> Texts) maui = session.MauiXaml!.Value;
        MauiXamlCode before = await maui.Code;
        session.MauiXaml = (Task.FromResult(await BackgroundWork.Run(() => before.Updated(generated))), maui.Texts);
        List<string> files = [.. generated.Select(g => g.Markup).Distinct(PathNames.Comparer)];
        foreach (string path in files)
        {
            tab.Lines?.Reset(path);
        }
        await session.SendBreakpointsAgainAsync(files);
    }

    /// <summary>The update handlers of a program run with Hot Reload told of an update it took (<see cref="ToldHandlers(DebugTab, DebugSession, HotReloadOutcome)"/>).</summary>
    private void ToldHandlers(RunningReload run, HotReloadOutcome outcome)
    {
        run.Browser?.Updated();
        if (run.Handlers is { } hook)
        {
            hook.Updated(outcome.UpdatedTypes);
        }
        else if (run.Session.Elsewhere && toldUnhandled.Add(run))
        {
            run.Says(HandlersUnreached, false);
        }
    }

    /// <summary>A tab's program's pages take the updates its server took, once it and the page debugged beside it both run.</summary>
    private void PagesOf(DebugTab tab)
    {
        if (tab.HotReload is not { } reload)
        {
            return;
        }
        reload.Browser.Pages = tab.Browser is { } refresh ? refresh.ApplyAsync : null;
        reload.Browser.Answered = () => IdeErrors.Observe(PagesGoneOnAsync(tab));
        reload.Browser.BothRun = () => tab.Session?.State == DebugState.Running && !view.Sessions.Any(t => t.Companion == tab && t.Session?.State == DebugState.Paused);
        if (tab.Browser is { } pages)
        {
            pages.Missed = () => UiThread.Post(() =>
            {
                reload.Browser.Missed();
                if (tab.HotReload == reload && reload.KeptInBrowser.Count > 0)
                {
                    SayInBrowser(tab, HotReload.BrowserKeeps(reload.KeptInBrowser, applied: true));
                }
            });
        }
    }

    /// <summary>A program's halves run on: its pages take what waited for that (<see cref="HotReload.GoneOnAsync"/>), and what
    /// became of it is said.</summary>
    private async Task PagesGoneOnAsync(DebugTab tab)
    {
        if (tab.HotReload is { } reload && await reload.GoneOnAsync() is ({ } took, { } said) && !disposed && tab.HotReload == reload && tab.IsLive)
        {
            // Said once its breakpoints are in the new code, as whoever reads it may load the page again at once.
            await RunInBrowserAsync(tab, took.Files);
            SayInBrowser(tab, said);
        }
    }

    private void SayInBrowser(DebugTab tab, Words said)
    {
        IReadOnlyList<string> kept = tab.HotReload?.KeptInBrowser ?? [];
        tab.Console.Say(DebuggingWords.HotReloadSaid(said), kept.Count > 0);
        FollowWaiting();
        Message?.Invoke(this, said);
        if (kept.Count > 0)
        {
            tab.Console.LinkSaid(DebuggingWords.HotReloadSaid(said), DebuggingWords.RestartLink, new RestartLink());
            LastApplied = new HotReloadOutcome(HotReloadResult.Applied, said) { KeptInBrowser = kept };
            Applied?.Invoke(this, LastApplied);
        }
    }

    /// <summary>A program's pages run the edits of files now: the session debugging the page beside it takes their lines as the
    /// page's from now, and binds their breakpoints again there; one that ends meanwhile has none left to bind.</summary>
    private async Task RunInBrowserAsync(DebugTab server, IReadOnlyList<string> files)
    {
        foreach (DebugTab page in view.Sessions.Where(t => t.Companion == server && t is { IsLive: true, Session: not null }).ToList())
        {
            foreach (string path in files)
            {
                page.Lines?.Reset(path);
            }
            try
            {
                await page.Session!.SendBreakpointsAgainAsync(files);
            }
            catch (DapException failed)
            {
                // Its connection closes a moment before the page's session is told ended.
                IdeLog.Write(IdeLog.Debugger, $"The page's breakpoints were not bound again: {failed.Reason}");
                if (page.IsLive)
                {
                    page.Console.Say(failed.Why, error: true);
                }
            }
        }
    }

    /// <summary>The program's update handlers told of an update it took, so a Blazor component renders it at once; a program
    /// in a container or on another machine, which Passenger's hook cannot reach, says once that its handlers are not called.</summary>
    private static void ToldHandlers(DebugTab tab, DebugSession session, HotReloadOutcome outcome)
    {
        if (tab.Handlers is { } hook)
        {
            hook.Updated(outcome.UpdatedTypes);
        }
        else if (session.Elsewhere && !tab.ToldUnhandled)
        {
            tab.ToldUnhandled = true;
            tab.Console.Say(HandlersUnreached);
        }
    }

    /// <summary>Files changed on disk: the pages of each web app debugged with Hot Reload kept up with its static files.</summary>
    public void FilesChanged(IReadOnlyCollection<string> paths)
    {
        UiThread.Check();
        foreach (BrowserRefresh browser in view.Sessions.Where(t => t.IsLive).Select(t => t.Browser).Concat(running.Select(r => r.Browser)).OfType<BrowserRefresh>())
        {
            browser.Changed(paths);
        }
        if (IsDebugging && paths.Select(PathNames.Canonical).Where(path => editors.Find(path) is null
            && (closed.ContainsKey(path) || view.Sessions.Any(t => t is { IsLive: true, Lines: { } lines } && lines.Known(path) is not null))).ToList() is { Count: > 0 } changed)
        {
            IdeErrors.Observe(FollowClosedAsync(changed));
        }
    }

    /// <summary>A file's text by the hashes a program's symbols record of it, where the folder keeps it (Local History, Git); null where it doesn't.</summary>
    public Func<string, IReadOnlyList<DapChecksum>, Task<byte[]?>> KeptText { get; set; } = (_, _) => Task.FromResult<byte[]?>(null);

    /// <summary>The closed files breakpoints stand in while a program is debugged, each with the text its breakpoints' lines are of.</summary>
    private readonly Dictionary<string, TextSnapshot> closed = new(StringComparer.Ordinal);

    /// <summary>Takes the closed files breakpoints stand in as they are as a session begins, its build's texts until its symbols say otherwise.</summary>
    private async Task SeeClosedAsync(DebugTab tab)
    {
        if (!view.Sessions.Any(t => t != tab && t.IsLive))
        {
            closed.Clear();
        }
        List<string> files = [.. Breakpoints.Files.Where(path => editors.Find(path) is null)];
        foreach ((string path, TextSnapshot text) in await ReadAsync(files))
        {
            if (!disposed && editors.Find(path) is null)
            {
                closed.TryAdd(path, text);
                tab.Lines?.Take(path, text);
            }
        }
    }

    private static Task<List<(string Path, TextSnapshot Text)>> ReadAsync(IReadOnlyList<string> files) => files.Count == 0 ? Task.FromResult<List<(string, TextSnapshot)>>([])
        : BackgroundWork.Run(() => files.Select(path => (path, CSharp.ServerPlaces.Read(path))).Where(read => read.Item2 is not null).Select(read => (read.path, read.Item2!)).ToList());

    /// <summary>Another program changed closed files: the lines of every program debugged go with what it changed, as an open file's
    /// with its edits, then the breakpoints in them, and the stop shown with both.</summary>
    private async Task FollowClosedAsync(IReadOnlyList<string> files)
    {
        bool moved = false;
        foreach (DebugTab tab in view.Sessions.Where(t => t.IsLive).ToList())
        {
            if (tab.Texts is { } texts)
            {
                moved |= await texts.LookAsync(files);
                IdeErrors.Observe(texts.SearchAsync([]));
            }
        }
        foreach ((string path, TextSnapshot now) in await ReadAsync([.. files.Where(closed.ContainsKey)]))
        {
            if (!disposed && editors.Find(path) is null)
            {
                CarryClosed(path, now);
            }
        }
        if (moved && !disposed)
        {
            LinesMoved();
        }
    }

    /// <summary>The breakpoints of a file changed while it was closed go to where their lines are now.</summary>
    private void CarryClosed(string path, TextSnapshot now)
    {
        if (closed.TryGetValue(path, out TextSnapshot? was) && !BuiltLines.Same(was, now))
        {
            closed[path] = now;
            Breakpoints.Carry(path, was.ToString(), now.ToString());
        }
    }

    /// <summary>How long a stop waits to be shown for what its files' hashes say of its lines; what comes later moves it.</summary>
    private static readonly TimeSpan LookedWithin = TimeSpan.FromMilliseconds(50);

    /// <summary>Waits for what a look says of the file of a stop's topmost own frame, where the arrow goes, as far as that is soon told:
    /// for <paramref name="looked"/>, at the files <paramref name="marked"/> as its stack was read, where it is one of them.</summary>
    private async Task LookAtTopAsync(BuiltTexts texts, Task<bool> looked, IReadOnlyList<string> marked, IReadOnlyList<LiveFrame> stack)
    {
        string? top = stack.FirstOrDefault(f => FrameRow.IsOwn(f) && f.Source?.Path is not null)?.Source?.Path;
        Task<bool> look = top is null || marked.Contains(top, StringComparer.Ordinal) ? looked : texts.LookAsync([FoundPaths.Canonical(top)]);
        IdeErrors.Observe(look.IsCompleted || await Task.WhenAny(look, Task.Delay(LookedWithin)) == look ? look : MoveOnceAsync(look));
        if (look != looked)
        {
            IdeErrors.Observe(MoveOnceAsync(looked));
        }
    }

    /// <summary>With a stop shown, looks at the files of its other frames, then for the texts not at hand.</summary>
    private async Task LookOnAsync(BuiltTexts texts, IReadOnlyList<LiveFrame> stack)
    {
        List<string> files = FilesOf(stack);
        await MoveOnceAsync(texts.LookAsync(files));
        await texts.SearchAsync(files);
    }

    /// <summary>Looks at the files marked, and for the texts of those not at hand, as a program's modules come, before its first stop
    /// would have to wait for it: one look at a time, another where more came meanwhile.</summary>
    private void LookAhead(DebugTab tab)
    {
        if (tab is { LooksAhead: false, Texts: { } texts, Session: { } session } && session.SymbolsLoaded != tab.LookedAhead)
        {
            tab.LooksAhead = true;
            IdeErrors.Observe(LookAheadAsync(tab, texts, session));
        }
    }

    private async Task LookAheadAsync(DebugTab tab, BuiltTexts texts, DebugSession session)
    {
        try
        {
            while (tab.LookedAhead != session.SymbolsLoaded && tab.Texts == texts)
            {
                tab.LookedAhead = session.SymbolsLoaded;
                await MoveOnceAsync(texts.LookAsync(FilesMarked()));
            }
        }
        finally
        {
            tab.LooksAhead = false;
        }
        await texts.SearchAsync([]);
    }

    private async Task MoveOnceAsync(Task<bool> look)
    {
        if (await look)
        {
            LinesMoved();
        }
    }

    /// <summary>A program was found to be built from another text of a file than it was taken to be: its breakpoints there are bound at
    /// their lines of that one, and what is shown already goes to where its lines are.</summary>
    private void OnTextFound(DebugTab tab, string path, bool late)
    {
        if (tab is { IsLive: true, Session: { } session })
        {
            IdeErrors.Observe(session.SendBreakpointsAgainAsync([path]));
        }
        if (late)
        {
            LinesMoved();
        }
    }

    /// <summary>The lines of files moved under what is shown of a stop: its marks, its values and its frames' places go with them, and
    /// the editor does while it stands where the stop took it.</summary>
    private void LinesMoved()
    {
        if (disposed)
        {
            return;
        }
        UpdateAllMarks();
        if (view.Frames.Count > 0)
        {
            view.ShowPlacesAgain();
        }
        ShowInlineValuesAgain();
        if (wentTo is { } went && went.Stop == shown && went.Frame == frame && editors.ActiveFile?.Path == went.Path && editors.CodeEditor.CaretPosition == went.Place
            && Current(went.Path, went.Frame) is var now && now != went.Place)
        {
            wentTo = went with { Place = now };
            Navigate?.Invoke(this, (went.Path, now));
        }
    }

    /// <summary>Where a stop's frame last took the editor.</summary>
    private (int Stop, DapStackFrame Frame, string Path, TextPosition Place)? wentTo;

    /// <summary>The files of code whose lines a stop shows or may be in: the open ones, and those breakpoints stand in.</summary>
    private List<string> FilesMarked() => [.. editors.Documents.Where(d => d.HoldsText).Select(d => d.Path).Concat(Breakpoints.Files).Where(IsCode).Distinct(StringComparer.Ordinal)];

    private static List<string> FilesOf(IReadOnlyList<LiveFrame> stack) => [.. stack.Where(FrameRow.IsOwn).Select(f => f.Source?.Path).OfType<string>().Select(FoundPaths.Canonical)];

    private static bool IsCode(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb" or RazorFiles.Component or RazorFiles.Page;

    /// <summary>What the banner over an open file says while the chosen program was built from another text of it that isn't at hand.</summary>
    private readonly Dictionary<OpenDocument, Words> differing = [];

    /// <summary>Says over a file, never over another's notice, that the chosen program was built from another text of it, or takes that back.</summary>
    private void SayDiffers(OpenDocument document)
    {
        if (chosen is not { IsLive: true, Texts: { } texts } || !texts.Differs(document.Path))
        {
            if (differing.Remove(document, out Words? said) && ReferenceEquals(document.Notice, said))
            {
                document.Notice = null;
            }
        }
        else if (document.Notice is null)
        {
            document.Notice = differing[document] = DebuggingWords.BuiltFromAnother;
        }
    }

    /// <summary>Why a program in a container or on another machine shows an update only as its code next runs.</summary>
    internal static Words HandlersUnreached => DebuggingWords.HandlersUnreached;

    /// <summary>A tab's program that took an apply's C#, whatever its XAML came to: the files' lines as the update was made of
    /// them are its program's from now (the built lines forget the edits it took in), their breakpoints are bound again in the
    /// new code, and a paused program's stop shown is read again where it now is. True when it took the edits, its marks to
    /// be drawn again.</summary>
    private async Task<bool> TakenAsync(DebugTab tab, DebugSession? applied, HotReloadOutcome outcome)
    {
        HotReloadOutcome its = outcome.Code;
        if (its.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply) || disposed || tab.Session is not { } session || session != applied || !tab.IsLive)
        {
            return false;
        }
        List<string> files = [.. its.Files.Where(f => !Xaml.XamlService.IsXaml(f)).Select(PathNames.Canonical)];
        // The stop shown keeps its place in the text, then the files' lines are the program's.
        bool shown = tab == chosen;
        (string Path, int Line)? shownAt = shown && executionPoint is { } point && files.Contains(point.Path) ? (point.Path, Current(point.Path, point.Line)) : null;
        foreach (string path in files)
        {
            tab.Lines?.Reset(path);
        }
        if (shownAt is { } now)
        {
            executionPoint = (now.Path, Built(now.Path, now.Line));
        }
        await session.SendBreakpointsAgainAsync(files);
        await RunInBrowserAsync(tab, its.RunInBrowser);
        // An update of code alone: XAML Hot Reload changes no module.
        if (its.Result == HotReloadResult.Applied && its.Modules.Count > 0 && !its.HandlersTold)
        {
            ToldHandlers(tab, session, its);
            tab.Browser?.Updated();
        }
        if (its.Result == HotReloadResult.Applied && session.State == DebugState.Paused && session.StoppedThread is int thread && tab == chosen && !disposed)
        {
            if (view.ShownSnapshot is null)
            {
                // The moments read at the stop are at the lines from before.
                windowAtStop = null;
                FollowTimeline(session);
            }
            try
            {
                await ChooseThread(ThreadChosen ?? thread);
            }
            catch (DapException error)
            {
                Message?.Invoke(this, DebuggingWords.StopNotShown(error.Why));
            }
        }
        return true;
    }

    /// <summary>Launches a plan's program under the debugger (after its build), its output in its tab's Console in the Debug
    /// window, or in a tab of the Terminal window when its configuration uses the terminal, beside any other program
    /// debugged; the plan's last session, still debugged, is stopped first. With <paramref name="elsewhere"/> the program
    /// runs on another machine (<see cref="DebugSession.Elsewhere"/>). Null once the session is open (the program may have
    /// ended already), else why it could not.</summary>
    public Task<Words?> StartAsync(Run.LaunchPlan plan, bool elsewhere = false, AdapterPlace? place = null, LiveApp? app = null, BuiltEdits? edits = null,
        string? copies = null, Working? work = null)
        => StartInTabAsync(plan, elsewhere, place, app: app, edits: edits, copies: copies, work: work, stop: work?.Stopping ?? default);

    /// <summary>Says whole in a tab's console why a start of <paramref name="name"/> opened no session, as the status bar has no
    /// room for it, as an error but where the person stopped it; once where its own tab said it already, and nowhere while
    /// another session of that name is live. Gives the words back.</summary>
    public Words NotStarted(string name, Words why, bool stopped = false)
    {
        UiThread.Check();
        if (disposed || ending || view.Sessions.Any(t => ReferenceEquals(t.NotStarted, why) || t.Name == name && t.IsLive))
        {
            return why;
        }
        DebugTab tab = Place(name);
        tab.HasEnded = true;
        tab.NotStarted = why;
        tab.OnStateChanged();
        tab.Console.Say(why, error: !stopped);
        tab.Console.Flush();
        IdeErrors.Observe(ChooseAsync(tab, say: false));
        return why;
    }

    /// <summary>Starts a plan's program in a tab, one of the <paramref name="copies"/> of a game a configuration (named)
    /// starts where given; a program of another processor once the debugger's host for it is had (<see cref="HostAsync"/>), each stage of
    /// that said by <paramref name="work"/> and ended by <paramref name="stop"/>.</summary>
    private async Task<Words?> StartInTabAsync(Run.LaunchPlan plan, bool elsewhere = false, AdapterPlace? place = null, DebugTab? tab = null, LiveApp? app = null,
        BuiltEdits? edits = null, string? copies = null, Working? work = null, CancellationToken stop = default)
    {
        string? adapterHost;
        try
        {
            (adapterHost, Words? missing) = await HostAsync(!elsewhere && place is null ? plan.RunsAs : null, work, stop);
            if (missing is not null)
            {
                return Refusals.Undebugged(plan.ProgramName, missing);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return DebuggingWords.DebuggingStopped(plan.Name);
        }
        Func<RunInTerminalArguments, Task<Run.TerminalRun>>? inTerminal = !elsewhere && place is null && plan.Console == Run.ConsoleKind.Terminal && RunInTerminal is { } run
            ? arguments => Run.GodotConsole.RunAsync(plan, arguments, asked => run(plan, asked))
            : null;
        bool hotReloadOn = HotReloadOn();
        // .NET Framework runs no startup hook and has no update handlers: an update's new code is what its methods run next.
        bool hooks = plan.OnNetFramework is null;
        // A program on this machine debugged with Hot Reload runs its update handlers as each update lands, through Passenger's hook.
        UpdateHandlerHook? hook = null;
        if (hotReloadOn && hooks && !elsewhere && place is null && UpdateHandlerHook.For(plan) is ({ } made, { } hooked))
        {
            (hook, plan) = (made, hooked);
        }
        // Recorded without it, the hook only places the entry each thread starts through, which recording moves.
        else if (hooks && !elsewhere && place is null && RecordsStarts)
        {
            plan = plan with { Environment = UpdateHandlerHook.Placing(plan, plan.Environment) };
        }
        // A Godot game, .NET Framework and a program built without run no startup hook: the debugger does its work as their .NET is first called into.
        DapFirstCall? firstCall = elsewhere || place is not null ? null : !hooks ? app?.FirstCall
            : plan.Godot is not null ? hook is not null || RecordsStarts ? Godot.GodotDebugging.ThreadStarts : null
            : hotReloadOn || RecordsStarts ? UpdateHandlerHook.PlacingIn(plan) : null;
        // A web app's pages kept up with its static files and its updates, through the SDK's own browser refresh.
        (BrowserRefresh? browser, Run.LaunchPlan refreshed, Words? unkept) = hotReloadOn && hooks && !elsewhere && place is null ? await BrowserRefresh.ForAsync(plan) : (null, plan, null);
        return await OpenAsync((built, log, output, starting) => DebugSession.LaunchAsync(refreshed, Breakpoints, OwnOf(refreshed), built, log, output, inTerminal, ColumnOf, hotReloadOn, starting, elsewhere, place,
            adapterHost, JustMyCode, SymbolServers(), firstCall),
            plan.Name, launched: true, inTerminal: inTerminal is not null, hotReloadOn: hotReloadOn, group: copies, tab: tab, app: app, plan: refreshed, edits: edits, hook: hook,
            browser: browser, unkept: unkept, copy: copies is not null);
    }

    /// <summary>The column (from one) a line (from zero) asks the debugger for, in the file's text (an open file's as it is
    /// now, else as saved): in Avalonia XAML, its attribute's (the one at <paramref name="place"/>, from zero) or its line's
    /// first name's; in C#, a lambda's body's for a breakpoint inside it (at <paramref name="place"/>), a query clause's
    /// expression where the line begins one, else where the line's code begins, so a lambda written after a statement's
    /// start is not taken for its line; none elsewhere, or on a blank line.</summary>
    private int? ColumnOf(string path, int line, string? attribute, int? place)
    {
        bool xaml = XamlBreakpoints.Compiled(path);
        if (!xaml && place is int column)
        {
            // Where the lambda's body begins now, should an edit at its start have left the breakpoint's place beside it.
            return (editors.Find(path)?.Syntax?.Current is { } parsed && LambdaBreakpoints.Of(parsed, line, column) is { } inside
                ? inside.Body - parsed.Text.GetLineStart(line)
                : column) + 1;
        }
        if (!xaml && Languages.Language.ForPath(path) != Languages.Language.CSharp)
        {
            return null;
        }
        if (CSharp.ServerPlaces.TextOf(editors, path) is not { } text || line < 0 || line >= text.LineCount)
        {
            return null;
        }
        if (xaml)
        {
            return XamlBreakpoints.Column(text, line, attribute, place);
        }
        LineSpan span = text.GetLine(line);
        int code = TextNavigation.IndentEnd(text, span);
        // A query clause the line begins with stops inside it, the compiler's lambda, each time it runs.
        if (code < span.End && QueryParse(path, text, code) is { } query && MethodBounds.QueryClauseOn(query, line) is int body)
        {
            return body - query.Text.GetLineStart(line) + 1;
        }
        return code < span.End ? code - span.Start + 1 : null;
    }

    /// <summary>A C# file's parse where a line's code beginning at <paramref name="code"/> begins with a word of a query: an
    /// open file's own, else its text parsed as its project compiles it; null for any other line.</summary>
    private ParsedText? QueryParse(string path, TextSnapshot text, int code)
    {
        int end = code;
        while (end < text.Length && SyntaxFacts.IsIdentifierPartCharacter(text[end]))
        {
            end++;
        }
        if (!SyntaxFacts.IsQueryContextualKeyword(SyntaxFacts.GetContextualKeywordKind(text.GetText(code, end - code))))
        {
            return null;
        }
        return editors.Find(path) is { } open ? open.Syntax?.Current : new ParsedText(CSharpParsing.Parse(text.ToString(), editors.ParseOptions(path)), text);
    }

    /// <summary>Attaches the debugger to a running .NET process beside any other program debugged, a 32-bit one once its host
    /// is had (<see cref="X86HostAsync"/>, by <paramref name="work"/>, whose stop ends the attach at any point, the program running on). With <paramref name="hotReload"/> it started held for
    /// Hot Reload, offered while Settings has it on (its build checked, <paramref name="builds"/>), told to <paramref name="handlers"/>;
    /// <paramref name="elsewhere"/> runs it on another machine, <paramref name="place"/> the adapter where it is; Stop lets it go on running where
    /// another program keeps it (<paramref name="startedElsewhere"/>) or the person does (<paramref name="kept"/>, an engine's editor); <paramref name="own"/>, its user code; <paramref name="functionsWorker"/>, a Functions app's worker (<see cref="DebugSession.FunctionsWorker"/>); <paramref name="firstCall"/>, evaluated as one started held first calls into its .NET, with Hot Reload or recording as the hook goes.</summary>
    public async Task<Words?> AttachAsync(int processId, string name, bool hotReload = false, bool elsewhere = false, AdapterPlace? place = null, string? group = null,
        LiveApp? app = null, BuiltEdits? edits = null, UpdateHandlerHook? handlers = null, BrowserRefresh? browser = null, Words? startedElsewhere = null,
        ProgramBuild? builds = null, Working? work = null, OwnCode? own = null, bool kept = false, bool heldForDebugger = false, RecorderRegion? recorder = null,
        bool functionsWorker = false, DapFirstCall? firstCall = null, string? attachedAs = null)
    {
        string? adapterHost = null;
        Words? unattached;
        try
        {
            (adapterHost, Words? missing) = await HostAsync(!elsewhere && place is null ? DotnetProcesses.ProcessorOf(processId) : null, work, work?.Stopping ?? default);
            unattached = missing is null ? null : NotStarted(name, Refusals.Unattached(name, missing));
        }
        catch (OperationCanceledException) when (work?.Stopping.IsCancellationRequested == true)
        {
            unattached = DebuggingWords.AttachingStopped(name);
        }
        if (unattached is not null)
        {
            // What the session would have taken goes with the refusal.
            handlers?.Dispose();
            browser?.Dispose();
            edits?.Dispose();
            recorder?.Dispose();
            return unattached;
        }
        bool hotReloadOn = hotReload && HotReloadOn();
        using CancellationTokenRegistration stopped = work?.Stopping.Register(() => UiThread.Post(() => LetGoAttaching(name))) ?? default;
        return await Recording(OpenAsync((built, log, output, starting) =>
        {
            if (work?.IsStopped == true)
            {
                throw new RefusedException(DebuggingWords.AttachingStopped(name));
            }
            TakeRefusal(name);
            return DebugSession.AttachAsync(processId, Breakpoints, own ?? new OwnCode(Own()), built, log, output, ColumnOf, starting, hotReloadOn, elsewhere, place, adapterHost: adapterHost,
                justMyCode: JustMyCode, symbolServers: SymbolServers(), heldForDebugger: heldForDebugger, recorder: recorder,
                profilesItself: heldForDebugger && ProfilesItself(recorder), functionsWorker: functionsWorker, firstCall: hotReloadOn || recorder is not null ? firstCall : null);
        }, name,
            launched: false, hotReloadOn: hotReloadOn, place: place, group: group, app: app, edits: edits, hook: hotReloadOn ? handlers : Unheld(handlers),
            browser: hotReloadOn ? browser : Unheld(browser), attachedWords: startedElsewhere, stopLetsGo: startedElsewhere is not null || kept, builds: builds, attachedAs: attachedAs), recorder);
    }

    /// <summary>What Attach to Process calls the program of a process (<paramref name="container"/>'s, by its id there): its name,
    /// with its id where another process of that name is debugged, whose own tab then says its id too; the tab's own where the
    /// process is debugged already, whose place the attach takes.</summary>
    public string NameAttached(string program, int process, string? container)
    {
        UiThread.Check();
        List<DebugTab> met = [.. view.Sessions.Where(t => t.IsLive && (t.Name == program || t.AttachedAs == program))];
        if (Debugging(process, container) is { } same && met.FirstOrDefault(t => t.AttachedAs is not null && t.Session == same) is { } again)
        {
            return again.Name;
        }
        TellApart(program);
        return met.Count == 0 ? program : Run.ProgramNames.WithId(program, process);
    }

    /// <summary>Names a live tab Attach to Process opened by its process too, where its name is one another program is to be
    /// debugged by, which then neither takes its place nor lets it go.</summary>
    public void TellApart(string name)
    {
        UiThread.Check();
        foreach (DebugTab tab in view.Sessions.Where(t => t.IsLive && t.AttachedAs is not null && t.Name == name).ToList())
        {
            if (tab.Session is { ProcessStarted: { IsCompletedSuccessfully: true } started })
            {
                tab.Name = Run.ProgramNames.WithId(name, started.Result);
                TabsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>An attach stopped before the debugger had its program is let go of; one it has stays, as a session of its own.</summary>
    private void LetGoAttaching(string name)
    {
        if (view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive) is { Session: null or { State: DebugState.Starting } } tab)
        {
            IdeErrors.Observe(StopAsync(tab));
        }
    }

    /// <summary>Whether a program started held for the debugger loads a profiler of its own: its start made no recorder's region
    /// (<paramref name="recorder"/>), and its environment, <paramref name="started"/> where known, or Passenger's own it inherits
    /// names one (<see cref="RecorderRegion.ProfilerNamedStarting"/>).</summary>
    private static bool ProfilesItself(RecorderRegion? recorder, IReadOnlyDictionary<string, string>? started = null) =>
        recorder is null && RecorderRegion.ProfilerNamedStarting(started ?? new Dictionary<string, string>());

    /// <summary>A start of a session given <paramref name="recorder"/>, which goes with it where it opens none.</summary>
    private static async Task<Words?> Recording(Task<Words?> opening, RecorderRegion? recorder)
    {
        Words? refused;
        try
        {
            refused = await opening;
        }
        catch
        {
            recorder?.Dispose();
            throw;
        }
        if (refused is not null)
        {
            recorder?.Dispose();
        }
        return refused;
    }

    /// <summary>Debugs a program another starts from <paramref name="plan"/> (func a Functions app's worker, Passenger's starter
    /// a Windows app package): the starter's output in the console from its first line, the debugger attached to the program
    /// <paramref name="started"/> finds, else failing with <paramref name="unfound"/>, and the starter ended with the session
    /// or a failed start, saying so; <paramref name="hotReload"/>, <paramref name="app"/>, <paramref name="by"/> and
    /// <paramref name="functionsWorker"/> as an attach takes them. Null once the session is open, else why not.</summary>
    public Task<Words?> StartThroughAsync(Run.LaunchPlan plan, Func<int, CancellationToken, Task<int?>> started, Words unfound, BuiltEdits? edits = null,
        Working? work = null, bool hotReload = false, LiveApp? app = null, string? by = null, RecorderRegion? recorder = null, bool functionsWorker = false)
    {
        System.Diagnostics.Process? starter = null;
        by ??= Path.GetFileNameWithoutExtension(plan.Program);
        bool hotReloadOn = hotReload && HotReloadOn();
        return Recording(OpenAsync(async (built, log, output, starting) =>
        {
            if (starter is not { } from)
            {
                throw new RefusedException(DebuggingWords.StarterUnstarted(by));
            }
            int debuggee = await started(from.Id, CancellationToken.None) is int found ? found
                : throw new RefusedException(DotnetProcesses.Runs(from) ? Ended(unfound) : DebuggingWords.StarterEnded(by, plan.Name));
            try
            {
                TakeRefusal(plan.Name);
                string? adapterHost = await HostOrFailAsync(DotnetProcesses.ProcessorOf(debuggee), work);
                return await DebugSession.AttachAsync(debuggee, Breakpoints, new OwnCode(Own()), built, log, output, ColumnOf, starting, hotReloadOn, adapterHost: adapterHost,
                    justMyCode: JustMyCode, symbolServers: SymbolServers(), heldForDebugger: true, recorder: recorder, profilesItself: ProfilesItself(recorder, plan.Environment),
                    functionsWorker: functionsWorker);
            }
            catch (Exception failed) when (failed is DapException or IOException or InvalidOperationException or TimeoutException)
            {
                throw new RefusedException(Ended(RefusedException.Of(failed)));
            }
        }, plan.Name, launched: false, hotReloadOn: hotReloadOn, app: app, plan: plan, edits: edits,
            starts: (() => plan.Placed(ChildProcesses.Command(plan.Program, plan.Arguments, plan.WorkingDirectory, plan.Environment)), process => starter = process),
            attachedWords: DebuggingWords.AttachedThroughStarter(plan.Name, by), inputFrom: DebuggingWords.InputThroughStarter(by)), recorder);

        // What the starter started would wait for a debugger that never comes, so the starter ends with the start.
        Words Ended(Words why) => DebuggingWords.StarterEnds(why, by, plan.Name);
    }

    /// <summary>The next attach to the program of a session's name fails as the debugger's failing to attach does, saying
    /// <paramref name="why"/>, for a test of what follows one.</summary>
    public void RefuseNextAttach(string name, string why) => refusedAttach = (name, why);

    /// <summary>A refusal of the next attach to a program of this name (<see cref="RefuseNextAttach"/>), thrown as the
    /// debugger's own.</summary>
    private void TakeRefusal(string name)
    {
        if (refusedAttach is { } refused && refused.Name == name)
        {
            refusedAttach = null;
            throw new InvalidOperationException(refused.Why);
        }
    }

    /// <summary>Attaches the debugger to an app on a device through Passenger's relay in it (<see cref="Run.Devices.DeviceLaunches"/>),
    /// with Hot Reload as Settings has it (a Debug build's runtime takes edits), each update told to <paramref name="handlers"/>;
    /// its console is the app's log, which its start writes there. Null once the session is open, else why it could not.</summary>
    public Task<Words?> AttachThroughRelayAsync(Run.LaunchPlan plan, Run.Devices.RelaySession relay, BuiltEdits? edits = null, LiveApp? app = null,
        UpdateHandlerHook? handlers = null)
    {
        bool hotReloadOn = HotReloadOn();
        Words where = plan.Device?.Target.Name is { } device ? Words.Verbatim(device) : plan.MacCatalyst is not null ? DebuggingWords.ThisMac : DebuggingWords.ItsDevice;
        return OpenAsync((built, log, output, starting) => DebugSession.AttachThroughRelayAsync(plan.Name, relay, Breakpoints, Own(), built, log, output, ColumnOf, starting, hotReloadOn,
            justMyCode: JustMyCode, symbolServers: SymbolServers()),
            plan.Name, launched: false, hotReloadOn: hotReloadOn, plan: plan, edits: edits, app: app, hook: hotReloadOn ? handlers : Unheld(handlers),
            attachedWords: DebuggingWords.AttachedOnDevice(plan.Name, where), inputFrom: DebuggingWords.InputOnDevice(where));
    }

    /// <summary>What no session will tell of an update (a hook, a browser refresh), let go of: null.</summary>
    private static T? Unheld<T>(T? held) where T : class, IDisposable
    {
        held?.Dispose();
        return null;
    }

    /// <summary>What a Godot game Debug starts begins its GDScript with: the enabled breakpoints in the project's scripts at
    /// their lines now, and whether its script errors stop it (GDScript Errors on); none of either while muted.</summary>
    public Godot.GodotScriptStart ScriptStart(string folder) => new(
        Breakpoints.Muted ? [] : [.. Breakpoints.All.Where(b => b.Enabled && Godot.GodotScriptAdapter.Takes(b.Path))
            .Select(b => (Resource: Passenger.Workspace.GodotResPaths.Of(folder, b.Path), Line: b.Line + 1))
            .Where(b => b.Resource is not null).Select(b => (b.Resource!, b.Line))],
        !Breakpoints.Muted && Breakpoints.ScriptErrors.Enabled);

    /// <summary>A GDScript file a game has reloaded as saved: its GDScript sessions' lines of it are the file's now, and its
    /// breakpoints go to them there.</summary>
    public async Task ScriptReloadedAsync(string path)
    {
        UiThread.Check();
        foreach (DebugTab tab in view.Sessions.Where(t => t.IsLive && t.Session is { Engine: DebugEngine.GDScript }).ToList())
        {
            tab.Lines?.Reset(path);
            await tab.Session!.SendBreakpointsAgainAsync([path]);
        }
    }

    /// <summary>The program with this process id loaded its code again, built from the files as they stand saved (a Unity
    /// Editor's own reload): its sessions' lines of each file edited since are the file's now, and its breakpoints go to them
    /// there, binding in the code loaded.</summary>
    public async Task CodeReloadedAsync(int process)
    {
        UiThread.Check();
        foreach (DebugTab tab in view.Sessions.Where(t => t.IsLive && t.Session == SessionOfProcess(process)).ToList())
        {
            List<string> files = [.. tab.Lines?.Files ?? []];
            foreach (string path in files)
            {
                tab.Lines!.Reset(path);
            }
            await tab.Session!.SendBreakpointsAgainAsync(files);
        }
    }

    /// <summary>What a Godot game's GDScript tab is called after the game's own.</summary>
    public static string ScriptsTab(string name) => $"{name} (GDScript)";

    /// <summary>Debugs a Godot game's GDScript beside its C#: a session of its own over the game's connection
    /// (<see cref="Godot.GodotScriptAdapter"/>), in a tab beside the game's (<see cref="DebugTab.Companion"/>), which stays
    /// chosen until a script stops; Stop there ends the game, as Stop of its C# does, and Detach lets its scripts run on
    /// unstopped. Null once the session is open, else why not.</summary>
    public Task<Words?> DebugScriptsAsync(Godot.GodotGame game, string name)
    {
        UiThread.Check();
        DebugTab? companion = view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive);
        InProcessEnd end = new($"GDScript adapter of {name}");
        Godot.GodotScriptAdapter adapter = new(game, end, () => StopAsync(name));
        adapter.Start();
        return OpenAsync((built, log, output, starting) => DebugSession.AttachInProcessAsync(end, DebugEngine.GDScript, name, Breakpoints, built, log, output, ColumnOf, starting),
            ScriptsTab(name), launched: false, companion: companion, attachedWords: DebuggingWords.ScriptsDebuggedHere(name));
    }

    /// <summary>Debugs a Godot game of GDScript alone (<see cref="Run.LaunchPlan.ScriptsAlone"/>): its GDScript session, in a tab
    /// of the plan's name, launches the game itself (<see cref="Godot.GodotScriptAdapter"/>), its console the game's output, or
    /// a tab of the Terminal window when its configuration uses the terminal, and Stop there ends it. Null once the session is
    /// open, else why not.</summary>
    public Task<Words?> LaunchScriptsAsync(Run.LaunchPlan plan, Godot.GodotGame game, string? copies = null)
    {
        UiThread.Check();
        Func<RunInTerminalArguments, Task<Run.TerminalRun>>? inTerminal = plan.Console == Run.ConsoleKind.Terminal && RunInTerminal is { } run
            ? arguments => Run.GodotConsole.RunAsync(plan, arguments, asked => run(plan, asked))
            : null;
        InProcessEnd end = new($"GDScript adapter of {plan.Name}");
        Godot.GodotScriptAdapter adapter = new(game, end, null);
        adapter.Start();
        return OpenAsync((built, log, output, starting) => DebugSession.LaunchInProcessAsync(end, DebugEngine.GDScript, plan, Breakpoints, built, log, output, inTerminal,
            ColumnOf, starting), plan.Name, launched: true, inTerminal: inTerminal is not null, group: copies, plan: plan, copy: copies is not null);
    }

    /// <summary>The live tabs of a configuration's game, one copy or several (<see cref="Run.GameCopies"/>), or of a multi-project
    /// configuration's projects, each by its place from one.</summary>
    public IReadOnlyList<(DebugTab Tab, int Copy)> CopiesOf(string configuration) =>
        [.. view.Sessions.Where(t => t.IsLive && t.Companion is null).Select(t => (Tab: t, Of: Run.GameCopies.Of(t.Plan?.Copy, t.Name)))
            .Where(c => c.Of.Configuration == configuration).Select(c => (c.Tab, c.Of.Place))];

    /// <summary>Makes the live tabs of a configuration's game copies of it, so Stop ends them with one more launched beside them.</summary>
    public void JoinCopies(string configuration)
    {
        UiThread.Check();
        foreach ((DebugTab tab, _) in CopiesOf(configuration))
        {
            tab.Copy = true;
            tab.Group = configuration;
        }
    }

    /// <summary>What a Blazor app's WebAssembly tab is called after the app's own.</summary>
    public static string BrowserTab(string name) => $"{name} (WebAssembly)";

    /// <summary>Where each folder's browser profile for debugging is kept: its own place in the state.</summary>
    private string BrowserProfiles => Folder is { } open ? Passenger.App.State.ProjectState.FolderOf(Passenger.App.State.StateStore.DefaultRoot, open)
        : Passenger.App.State.StateStore.Cache();

    /// <summary>Debugs a Blazor Web App's WebAssembly half beside its server: a session of its own in a Chromium browser
    /// (<see cref="WebAssemblyAdapter"/>), in a tab beside the server's (<see cref="DebugTab.Companion"/>), which stays
    /// chosen until the page stops; Stop there stops the app, as Stop of the server does. Null once the session is open,
    /// else why not.</summary>
    public Task<Words?> DebugBrowserAsync(Run.LaunchPlan plan, BrowserDebugging browser)
    {
        UiThread.Check();
        string name = plan.Name;
        DebugTab? companion = view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive);
        InProcessEnd end = new($"WebAssembly adapter of {name}");
        // Asked from the adapter's own thread, which answers its session once the server has ended.
        WebAssemblyAdapter adapter = new(browser, BrowserProfiles, name, end, OwnOf(plan), () => UiThread.InvokeAsync(async () =>
        {
            await StopAsync(name);
            return true;
        }));
        adapter.Start();
        return OpenAsync((built, log, output, starting) => DebugSession.AttachInProcessAsync(end, DebugEngine.WebAssembly, BrowserTab(name), Breakpoints, built, log, output,
            ColumnOf, starting), BrowserTab(name), launched: false, companion: companion, inBrowser: (browser.Projects, plan.Project!),
            attachedWords: DebuggingWords.ComponentsDebuggedHere(name, browser.Browser.Name));
    }

    /// <summary>Debugs a standalone Blazor WebAssembly app in a Chromium browser: its WebAssembly session, in a tab of the
    /// plan's name, launches the development server itself (<see cref="WebAssemblyAdapter"/>), its console the server's
    /// output and the page's, and Stop there ends both. Null once the session is open, else why not.</summary>
    public Task<Words?> LaunchBrowserAsync(Run.LaunchPlan plan, BrowserDebugging browser)
    {
        UiThread.Check();
        InProcessEnd end = new($"WebAssembly adapter of {plan.Name}");
        WebAssemblyAdapter adapter = new(browser, BrowserProfiles, plan.Name, end, OwnOf(plan), null);
        adapter.Start();
        return OpenAsync((built, log, output, starting) => DebugSession.LaunchInProcessAsync(end, DebugEngine.WebAssembly, plan, Breakpoints, built, log, output, null,
            ColumnOf, starting), plan.Name, launched: true, plan: plan, inBrowser: (browser.Projects, plan.Project!));
    }

    /// <summary>Launches another program in a native tab, with hooks installed before its adapter starts.</summary>
    public Task<DebugLaunch> StartAdditionalAsync(Run.LaunchPlan plan, CancellationToken cancellation = default, Action<DebugTab>? configure = null, Working? work = null)
        => OpenAdditionalAsync(plan.Name, tab => StartInTabAsync(plan, tab: tab, work: work, stop: cancellation), null, cancellation, configure);

    /// <summary>Attaches another process in a native tab without replacing a sibling session; one started for Hot Reload with
    /// Passenger's update handlers hook (<paramref name="reload"/>: a test host VSTest started) takes both while Settings has
    /// Hot Reload on, the hook let go otherwise.</summary>
    public Task<DebugLaunch> AttachAdditionalAsync(int pid, string name, CancellationToken cancellation = default, Action<DebugTab>? configure = null,
        UpdateHandlerHook? reload = null, RecorderRegion? recorder = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pid);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        // Started for Hot Reload (DOTNET_MODIFIABLE_ASSEMBLIES=debug) with its update handlers' hook, as Settings has it on.
        bool hotReloadOn = reload is not null && HotReloadOn();
        UpdateHandlerHook? hook = hotReloadOn ? reload : Unheld(reload);
        return OpenAdditionalAsync(name, tab => Recording(OpenAsync(async (built, log, output, starting) =>
            await DebugSession.AttachAsync(pid, Breakpoints, new OwnCode(Own()), built, log, output, ColumnOf, starting, hotReloadOn,
                adapterHost: await HostOrFailAsync(DotnetProcesses.ProcessorOf(pid), null), justMyCode: JustMyCode, symbolServers: SymbolServers(), heldForDebugger: true,
                recorder: recorder, profilesItself: ProfilesItself(recorder)), name, launched: false, hotReloadOn: hotReloadOn, hook: hook, tab: tab), recorder),
            pid, cancellation, configure);
    }

    private async Task<DebugLaunch> OpenAdditionalAsync(string name, Func<DebugTab, Task<Words?>> open, int? attachedProcessId,
        CancellationToken cancellation, Action<DebugTab>? configure)
    {
        UiThread.Check();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (ending)
        {
            throw new RefusedException(Refusals.WorkspaceEnding);
        }
        cancellation.ThrowIfCancellationRequested();
        DebugTab tab = Place(name, replace: false);
        tab.TestHost = true;
        Task<Words?>? opening = null;
        try
        {
            tab.RestartFor = _ =>
            {
                tab.Console.Say(DebuggingWords.ResourceNeedsRestartLine, error: true);
                return Task.FromResult(false);
            };
            configure?.Invoke(tab);
            cancellation.ThrowIfCancellationRequested();
            opening = open(tab);
            if (await opening.WaitAsync(cancellation) is { } failure)
            {
                throw new RefusedException(failure);
            }
            DebugSession session = tab.Session ?? throw new RefusedException(DebuggingWords.SessionNotStarted);
            int processId = await session.ProcessStarted.WaitAsync(Waits.Of(TimeSpan.FromSeconds(30)), cancellation);
            if (attachedProcessId is int expected && processId != expected)
            {
                throw new RefusedException(DebuggingWords.AttachedAnother);
            }
            cancellation.ThrowIfCancellationRequested();
            if (ending || disposed || tab.OpeningStopped || !view.Sessions.Contains(tab))
            {
                throw new RefusedException(DebuggingWords.SessionEndedDuringLaunch);
            }
            return new DebugLaunch(tab, processId);
        }
        catch
        {
            tab.OpeningStopped = true;
            if (opening is not null)
            {
                Send(opening);
            }
            try
            {
                await StopAsync(tab);
                if (opening is not null)
                {
                    // The start ends before its caller hears it was given up, so what the start says of its end is said first.
                    await ((Task)opening).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                }
            }
            finally
            {
                if (tab.Session is { State: not DebugState.Ended } session)
                {
                    await session.CloseAsync();
                }
                if (tab.Session is null)
                {
                    tab.HasEnded = true;
                    tab.OnStateChanged();
                }
            }
            throw;
        }
    }

    /// <summary>Starts a session in a tab of its own, its output in the tab's Console, which a program it launched reads what is
    /// typed into (one attached to reads its input <paramref name="inputFrom"/>, by default its container or its starter). The
    /// tab is chosen, and its session <see cref="Session"/> from its first moment, so Stop is there as soon as a session begins.
    /// A start that failed leaves its tab ended, with no session. Tabs of one <paramref name="group"/> (a container run's
    /// services) take Hot Reload's changes together; its tab holds an inspected <paramref name="app"/> and given edits.</summary>
    private async Task<Words?> OpenAsync(Func<BuiltLines, Action<Words>, Action<OutputEvent>, Action<DebugSession>, Task<DebugSession>> open, string name, bool launched,
        bool inTerminal = false, bool hotReloadOn = false, AdapterPlace? place = null, string? group = null, DebugTab? tab = null, LiveApp? app = null,
        Run.LaunchPlan? plan = null, BuiltEdits? edits = null, UpdateHandlerHook? hook = null, DebugTab? companion = null, Words? attachedWords = null,
        BrowserRefresh? browser = null, Words? unkept = null, (IReadOnlyList<string> Projects, string Program)? inBrowser = null, bool copy = false,
        bool stopLetsGo = false, (Func<System.Diagnostics.ProcessStartInfo> Start, Action<System.Diagnostics.Process> Started)? starts = null,
        ProgramBuild? builds = null, Words? inputFrom = null, string? attachedAs = null)
    {
        UiThread.Check();
        // A start that opens no session lets go of its update handlers' hook and its pages' refresh with it.
        Words Unopened(Words why)
        {
            hook?.Dispose();
            browser?.Dispose();
            return why;
        }
        // A start that comes after its folder was left would open in the next folder's Debug window, which is not its own.
        if (disposed)
        {
            return Unopened(DebuggingWords.FolderClosed(name));
        }
        if (ending)
        {
            return Unopened(Refusals.WorkspaceEnding);
        }
        if (tab is null && attachedAs is null)
        {
            TellApart(name);
        }
        // A program debugged again takes its last session's place, which is let go first.
        if (tab is null && view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive) is { } again)
        {
            if (WhyNotEnded(again) is { } kept)
            {
                edits?.Dispose();
                return Unopened(kept);
            }
            await EndAsync(again);
            if (disposed)
            {
                return Unopened(DebuggingWords.FolderClosed(name));
            }
        }
        if (disposed || ending)
        {
            return Unopened(DebuggingWords.EndedDuringLaunch);
        }
        tab ??= Place(name, attachedAs: attachedAs);
        tab.Companion = companion;
        tab.Group = group ?? tab.Group;
        tab.Copy = copy;
        tab.StopLetsGo = stopLetsGo;
        tab.App = app ?? tab.App;
        tab.Plan = plan;
        tab.InputFrom = launched ? null : inputFrom ?? (place is { } there ? DebuggingWords.InputInContainer(there.Where) : DebuggingWords.InputFromWhatStarted);
        // A program in a container names its container's addresses, reached here where the container publishes them.
        tab.Console.Links.Reaching = place?.Reaching is { } reaching ? (_, address) => reaching(address) : null;
        view.TelemetryChanged();
        tab.LetGoOfHooks();
        tab.Handlers = hook;
        tab.Browser = browser;
        DebugTab says = tab;
        if (hook is not null)
        {
            hook.Says = says.Console.Say;
        }
        if (browser is not null)
        {
            browser.Says = says.Console.Say;
        }
        if (unkept is not null)
        {
            tab.Console.Say(unkept);
        }
        // Followed since the build read the files where it began there, else from now: an edit made since is one Apply takes.
        BuiltEdits own = edits ?? Building(hotReloadOn);
        BuiltLines built = own.Lines;
        HotReload? reload = hotReloadOn ? own.Reload ?? new HotReload(built, Server, editors, Reads) : null;
        if (reload is null)
        {
            own.Reload?.End();
        }
        reload?.Builds(builds ?? ProgramBuild.Of(plan));
        own.Take();
        tab.Lines = built;
        tab.HotReload = reload;
        PagesOf(tab);
        IdeErrors.Observe(SeeClosedAsync(tab));
        await FollowClosedLambdasAsync();
        // A companion's tab is chosen once its program stops there, its program's own staying in front until then.
        if (companion is null)
        {
            await ChooseAsync(tab);
        }
        if (disposed || ending || tab.OpeningStopped || !view.Sessions.Contains(tab))
        {
            reload?.End();
            tab.HasEnded = true;
            tab.OnStateChanged();
            return DebuggingWords.EndedBeforeLaunch(name);
        }
        if (tab == chosen)
        {
            view.SetState(DebugState.Starting);
            view.ShowDetachable(false);
        }
        OutputView shown = tab.Console;
        shown.Sink.FollowLog();
        if (inTerminal)
        {
            shown.Say(DebuggingWords.RunsInTerminalWindow(name));
        }
        else if (!launched && starts is { } starter)
        {
            shown.Say(attachedWords ?? Words.Verbatim(string.Empty));
            if (await FollowAsync(starter.Start, shown, tab) is { } process)
            {
                tab.FollowedStarts = true;
                starter.Started(process);
            }
        }
        else if (!launched && place?.Output is { } follow)
        {
            await FollowAsync(follow, shown, tab);
        }
        else if (!launched)
        {
            shown.Say(attachedWords ?? AttachedConsole);
        }
        if (plan?.NotDebugged is { } notDebugged)
        {
            shown.Say(notDebugged);
        }
        foreach (Words note in plan?.Notes ?? [])
        {
            shown.Say(note);
        }
        Message?.Invoke(this, DebuggingWords.DebuggingName(name));
        DebugSession? starting = null;
        try
        {
            ConsoleSink console = shown.Sink;
            DebugSession session = await open(built, line => shown.Say(line), output =>
            {
                ConsoleStream? stream = output.Category switch
                {
                    DapOutputCategories.Stdout => ConsoleStream.Output,
                    DapOutputCategories.Stderr => ConsoleStream.Error,
                    DapOutputCategories.Telemetry => null,
                    _ => ConsoleStream.System,
                };
                if (output.LoggedBy is not null)
                {
                    // A tracepoint's line, the debugger's, marked apart from the program's own, its place a link to its breakpoint.
                    (Breakpoint By, string Place)? logged = Volatile.Read(ref starting)?.LoggedBy(output);
                    string line = console.Logged(output.Output, logged?.Place);
                    if (logged is { } by && line.Length > by.Place.Length)
                    {
                        UiThread.Post(() => shown.Links.Claim(line, line.Length - by.Place.Length, by.Place.Length, new BreakpointLink(by.By)));
                    }
                }
                else if (output.Category == DapOutputCategories.ProgramLog)
                {
                    console.ProgramLogged(output.Output);
                }
                else if (stream is { } into)
                {
                    console.Write(output.Output, into);
                }
                if (output.Failed == true)
                {
                    UiThread.Post(() => OnPageFailed(tab));
                }
                tab.OnProgramOutput(output);
            }, made =>
            {
                starting = made;
                tab.Session = made;
                made.SnapshotTaken += (taken, point) => KeepSnapshot(tab, taken, point);
                made.ProgressChanged += (_, _) => OnEngineWork(tab);
                made.ModulesChanged += (_, _) => LookAhead(tab);
                made.FirstCallFailed += (_, why) => tab.App?.NotLoaded(why);
                RecordFromStart(made);
                made.InBrowser = inBrowser ?? (plan is { InBrowser.Count: > 0, Project: { } project, Browser: null } ? (plan.InBrowser, project) : null);
                made.XamlAtRunTime = tab.App?.Kind == LiveAppKind.Wpf;
                made.XamlCompiled = tab.App?.Kind == LiveAppKind.WinUI;
                // A MAUI app's XAML is code its build wrote, whether or not its inspector went in (a trimmed build takes none).
                if (plan is { Built: { } program, Project: { } built } && (tab.App?.Kind == LiveAppKind.Maui || plan.BuildsMaui))
                {
                    Passenger.Workspace.WorkspaceModel? read = plan.Workspace;
                    made.MauiXaml = (BackgroundWork.Run(() => MauiXamlCode.Read(program, Path.GetDirectoryName(built)!, MauiXamlCode.Libraries(read, built, program))),
                        path => CSharp.ServerPlaces.TextOf(editors, path));
                }
                made.XamlElementPlace = (path, line, attribute, place) => CSharp.ServerPlaces.TextOf(editors, path) is { } text ? XamlBreakpoints.ElementPlace(text, line, attribute, place) : null;
                if (made.XamlAtRunTime && plan is { Project: { } wpf } && plan.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, wpf)) is { Evaluated: not null } evaluated
                    && (evaluated.Property(Passenger.Host.CarriedProperties.XamlDebuggingInformation) is not { } recorded || !recorded.Equals("true", StringComparison.OrdinalIgnoreCase)))
                {
                    made.XamlUnplaced = DebuggingWords.XamlUnplaced(Path.GetFileNameWithoutExtension(plan.Project));
                }
                if (disposed || ending || tab.OpeningStopped || !view.Sessions.Contains(tab))
                {
                    // Stopped as its adapter started, before there was a session to stop: its start fails as one stopped.
                    stoppedStarting.Add(made);
                    Send(made.CloseAsync());
                    return;
                }
                if (tab == chosen)
                {
                    view.Tree.Load = reference => MembersAsync(made, reference);
                }
                // The toolbar's Stop shows, and Stop runs, while the debugger waits for the program.
                StateChanged?.Invoke(this, EventArgs.Empty);
                tab.OnStateChanged();
            });
            if (disposed || ending || tab.OpeningStopped || !view.Sessions.Contains(tab))
            {
                await session.CloseAsync();
                reload?.End();
                tab.HasEnded = true;
                tab.OnStateChanged();
                return DebuggingWords.EndedBeforeLaunch(name);
            }
            reload?.Opened(session);
            tab.HotReload = reload;
            if (launched && !inTerminal)
            {
                shown.Input = new ConsoleInput(text => Send(session.InputAsync(text)), () => Send(session.CloseInputAsync()));
            }
            session.StateChanged += (_, _) => IdeErrors.Observe(OnStateChanged(tab));
            await OnStateChanged(tab);
            return null;
        }
        catch (Exception error) when (error is DapException or IOException or InvalidOperationException or TimeoutException)
        {
            bool stopped = starting is not null && stoppedStarting.Remove(starting);
            reload?.End();
            Words failed = stopped
                ? launched ? DebuggingWords.DebuggingStopped(name) : DebuggingWords.StoppedAsAttached(name)
                : DebuggingWords.CouldNotDebug(name, RefusedException.Of(error));
            // Its output followed from outside (a container's log) ends with the start, whichever tab is the window's.
            StopFollowing(tab);
            if (disposed || !view.Sessions.Contains(tab))
            {
                // Another session took its tab meanwhile (Debug again): this one's end is not shown over it.
                return failed;
            }
            // Its tab stays to say so, with no session: a caller asks Session whether it began.
            tab.Session = null;
            tab.Lines = null;
            tab.HasEnded = true;
            tab.OnStateChanged();
            shown.Say(failed, error: !stopped);
            tab.NotStarted = failed;
            shown.Flush();
            if (tab == chosen)
            {
                view.SetState(DebugState.Ended);
            }
            Message?.Invoke(this, failed);
            StateChanged?.Invoke(this, EventArgs.Empty);
            if (tab == chosen && Next() is { } next)
            {
                await ChooseAsync(next, say: false);
            }
            return failed;
        }
    }

    /// <summary>A program's output followed from outside into its console (a container's log, which an attach gets none of
    /// through the protocol), from before the debugger lets it go until its session's end has let its last words land.</summary>
    private async Task<System.Diagnostics.Process?> FollowAsync(Func<System.Diagnostics.ProcessStartInfo> follow, OutputView console, DebugTab tab)
    {
        System.Diagnostics.Process process;
        try
        {
            System.Diagnostics.ProcessStartInfo start = follow();
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            // Its fork off the window's thread.
            process = await ChildProcesses.StartAsync(start);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            console.Say(DebuggingWords.OutputUnfollowed(RefusedException.Of(failed)));
            return null;
        }
        if (disposed || !view.Sessions.Contains(tab))
        {
            // Its tab went as it started (closed, taken by another, its folder left), and its follower with it.
            ChildProcesses.Kill(process);
            return null;
        }
        tab.Following = process;
        ConsoleSink sink = console.Sink;
        // For the program's life, as its output is: no screenshot waits on it. Its last words land as its follower ends.
        IdeErrors.Observe(BackgroundWork.Unheld(() => sink.PumpAsync(ChildProcesses.Output(process), ConsoleStream.Output)));
        IdeErrors.Observe(BackgroundWork.Unheld(() => sink.PumpAsync(ChildProcesses.Errors(process), ConsoleStream.Error)));
        return process;
    }

    /// <summary>Ends a tab's following of its program's output a moment after its session ended, its last words in.</summary>
    private static void StopFollowing(DebugTab tab)
    {
        if (tab.Following is not { } process)
        {
            return;
        }
        tab.Following = null;
        tab.FollowedStarts = false;
        IdeErrors.Observe(Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ => ChildProcesses.Kill(process), TaskScheduler.Default));
    }

    /// <summary>A program run with Hot Reload through the debugger rather than dotnet watch (a run's service: a container's,
    /// whose image has no SDK, or an Aspire AppHost's; a Godot game, which runs no startup hook): attached quietly, no breakpoint
    /// sent and no stop shown, so Apply Hot Reload Changes and a save apply the edits to it; ended with its run. Its built lines
    /// follow the edits for a restart on its build.</summary>
    public sealed record RunningReload(string Name, DebugSession Session, HotReload Reload, BuiltLines Lines, Action<Words, bool> Says) : IHotReloadTarget
    {
        /// <summary>Passenger's hook in its program, which runs its update handlers after each update; null where it has none.</summary>
        internal UpdateHandlerHook? Handlers { get; init; }

        /// <summary>The SDK's browser refresh of its pages, a web service's; null for any other.</summary>
        internal BrowserRefresh? Browser { get; init; }

        /// <summary>The Avalonia, WPF or .NET MAUI app it is, its inspector in it, whose XAML edits apply after its C# (a MAUI app's with
        /// it); null for any other.</summary>
        internal LiveTree.LiveApp? App { get; init; }

        HotReload? IHotReloadTarget.HotReload => Reload;

        bool IHotReloadTarget.Quiet => true;

        void IHotReloadTarget.Say(Words line, bool error) => Says(line, error);
    }

    private readonly List<RunningReload> running = [];

    /// <summary>The programs run with Hot Reload told once that their update handlers are not called.</summary>
    private readonly HashSet<RunningReload> toldUnhandled = [];

    /// <summary>The programs run with Hot Reload through the debugger, while they run.</summary>
    public IReadOnlyList<RunningReload> Running => running;

    /// <summary>Attaches quietly for Hot Reload alone to a program run, which Run with Hot Reload (a run's service, a Godot
    /// game) held at its start with DOTNET_MODIFIABLE_ASSEMBLIES=debug: the attach lets it go. What its applies come to is said by
    /// <paramref name="says"/>, where its output is, each told to <paramref name="handlers"/> it started with; its build,
    /// which Hot Reload checks, <paramref name="builds"/>; its user code <paramref name="own"/>, the folders' own where not
    /// given; <paramref name="firstCall"/>, evaluated as it first calls into its .NET. Null once attached, else why not.</summary>
    public Task<Words?> AttachForHotReloadAsync(int processId, string name, Action<Words, bool> says, AdapterPlace? place = null,
        CancellationToken cancellation = default, BuiltEdits? edits = null, UpdateHandlerHook? handlers = null, BrowserRefresh? browser = null,
        LiveTree.LiveApp? app = null, ProgramBuild? builds = null, OwnCode? own = null, DapFirstCall? firstCall = null) =>
        AttachQuietlyAsync(name, async (built, starting) => await DebugSession.AttachAsync(processId, Breakpoints, own ?? new OwnCode(Own()), built, _ => { }, _ => { }, starting: starting,
            hotReload: true, place: place, quiet: true,
            adapterHost: await HostOrFailAsync(place is null ? DotnetProcesses.ProcessorOf(processId) : null, null), firstCall: firstCall), says, cancellation, edits, handlers, browser, app, builds);

    /// <summary>Attaches quietly for Hot Reload alone, as <see cref="AttachForHotReloadAsync"/> does, to an app Run started on
    /// a device through Passenger's relay in it (<see cref="Run.Devices.DeviceLaunches.PutRelayAsync"/>), whose start waits
    /// there until the attach lets it go, each update told to <paramref name="handlers"/>. Null once attached, else why not.</summary>
    public Task<Words?> AttachForHotReloadThroughRelayAsync(Run.Devices.RelaySession relay, string name, Action<Words, bool> says, CancellationToken cancellation,
        BuiltEdits? edits, LiveTree.LiveApp? app, ProgramBuild? builds, UpdateHandlerHook? handlers) =>
        AttachQuietlyAsync(name, (built, starting) => DebugSession.AttachThroughRelayAsync(name, relay, Breakpoints, Own(), built, _ => { }, _ => { }, starting: starting, hotReload: true,
            quiet: true), says, cancellation, edits, handlers, null, app, builds);

    /// <summary>A quiet session for Hot Reload alone, opened by <paramref name="attach"/> over the lines built and handed the
    /// session as it begins, kept among <see cref="Running"/> until it ends. Null once attached, else why not.</summary>
    private async Task<Words?> AttachQuietlyAsync(string name, Func<BuiltLines, Action<DebugSession>, Task<DebugSession>> attach, Action<Words, bool> says,
        CancellationToken cancellation, BuiltEdits? edits, UpdateHandlerHook? handlers, BrowserRefresh? browser, LiveTree.LiveApp? app, ProgramBuild? builds)
    {
        UiThread.Check();
        if (disposed)
        {
            edits?.Dispose();
            handlers?.Dispose();
            browser?.Dispose();
            return DebuggingWords.HotReloadFolderClosed(name);
        }
        // Followed since the build read the files where it began there, else from now: an edit made meanwhile is one Apply takes.
        using BuiltEdits own = edits ?? Building(hotReload: true);
        BuiltLines built = own.Lines;
        HotReload tracked = own.Reload ?? new HotReload(built, Server, editors, Reads);
        tracked.Builds(builds);
        DebugSession? attaching = null;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using CancellationTokenRegistration stopped = cancellation.Register(() => UiThread.Post(() =>
            {
                if (attaching is { } pending)
                {
                    Send(pending.CloseAsync());
                }
            }));
            DebugSession session = await attach(built, session => attaching = session);
            cancellation.ThrowIfCancellationRequested();
            if (disposed || ending)
            {
                throw new EndedException(DebuggingWords.HotReloadAttachEnded);
            }
            RunningReload reload = new(name, session, tracked, built, says) { Handlers = handlers, Browser = browser, App = app };
            tracked.Browser.Pages = browser is null ? null : browser.ApplyAsync;
            if (handlers is not null)
            {
                handlers.Says = says;
            }
            if (browser is not null)
            {
                browser.Says = says;
                browser.Missed = () => UiThread.Post(() =>
                {
                    tracked.Browser.Missed();
                    FollowWaiting();
                    if (tracked.KeptInBrowser.Count > 0)
                    {
                        says(DebuggingWords.HotReloadSaid(HotReload.BrowserKeeps(tracked.KeptInBrowser, applied: true)), true);
                    }
                });
            }
            tracked.Opened(session);
            own.Take();
            running.Add(reload);
            FollowWaiting();
            session.StateChanged += (_, _) =>
            {
                if (session.State == DebugState.Ended && running.Remove(reload))
                {
                    reload.Reload.End();
                    reload.Handlers?.Dispose();
                    reload.Browser?.Dispose();
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }
                else if (session.State == DebugState.Paused && running.Contains(reload))
                {
                    // Never shown while quiet: a Debugger.Break in its code goes on as a run would.
                    Send(session.ContinueAsync());
                }
            };
            StateChanged?.Invoke(this, EventArgs.Empty);
            return null;
        }
        catch (Exception error) when (error is DapException or IOException or InvalidOperationException or TimeoutException)
        {
            handlers?.Dispose();
            browser?.Dispose();
            if (attaching is not null)
            {
                await attaching.CloseAsync();
            }
            return DebuggingWords.HotReloadUnattached(name, RefusedException.Of(error));
        }
        catch
        {
            handlers?.Dispose();
            browser?.Dispose();
            if (attaching is not null)
            {
                await attaching.CloseAsync();
            }
            throw;
        }
    }

    /// <summary>Debugs a program run with Hot Reload (<see cref="Running"/>) as it runs by its own quiet session, which a
    /// program Hot Reload changed must keep (its runtime takes no other debugger and lets this one go never): the session
    /// in a Debug tab of its own, of <paramref name="group"/> and holding <paramref name="app"/>, the breakpoints sent, its
    /// Hot Reload and built lines kept, its console the program's output where its place follows it. Null once it debugs,
    /// else why not.</summary>
    public async Task<Words?> DebugQuietAsync(DebugSession quiet, string? group = null, LiveApp? app = null)
    {
        UiThread.Check();
        if (running.FirstOrDefault(r => r.Session == quiet) is not { } reload || quiet.State == DebugState.Ended)
        {
            return DebuggingWords.NotRunWithHotReload(quiet.ProgramNamed);
        }
        if (disposed || ending)
        {
            return Refusals.WorkspaceEnding;
        }
        running.Remove(reload);
        DebugTab tab = Place(reload.Name);
        tab.Group = group;
        tab.App = app;
        tab.Lines = reload.Lines;
        tab.HotReload = reload.Reload;
        tab.Handlers = reload.Handlers;
        tab.Browser = reload.Browser;
        if (reload.Handlers is { } hook)
        {
            hook.Says = tab.Console.Say;
        }
        if (reload.Browser is { } browser)
        {
            browser.Says = tab.Console.Say;
        }
        PagesOf(tab);
        tab.Session = quiet;
        quiet.StateChanged += (_, _) => IdeErrors.Observe(OnStateChanged(tab));
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (quiet.Place?.Output is { } follow)
        {
            await FollowAsync(follow, tab.Console, tab);
        }
        else
        {
            tab.Console.Say(AttachedConsole);
        }
        await quiet.DebugAsync();
        await ChooseAsync(tab);
        Message?.Invoke(this, DebuggingWords.DebuggingName(reload.Name));
        await OnStateChanged(tab);
        return null;
    }

    /// <summary>A restart of the programs run with Hot Reload whose edits it could not apply, made as <paramref name="restart"/>
    /// says; declined, those edits are not asked about again until the next edit.</summary>
    private async Task<bool> RestartRunningAsked(HotReloadOutcome outcome, HotReloadRestart restart)
    {
        if (await restart(outcome, true))
        {
            return true;
        }
        foreach (RunningReload reload in running.Where(r => outcome.Restart.Contains(r.Name)))
        {
            reload.Reload.RestartDeclined();
        }
        FollowWaiting();
        return false;
    }

    /// <summary>Restarts the programs run with Hot Reload whose edits it could not apply (a container run's services, built
    /// again and restarted); true once they are. The window's.</summary>
    public Func<HotReloadOutcome, Task<bool>> RestartRunningFor { get; set; } = _ => Task.FromResult(false);

    /// <summary>What several programs' Apply Changes came to, as one: the gravest result, each one's words that say more than
    /// that nothing changed, and the programs that need a restart.</summary>
    internal static HotReloadOutcome Together(IReadOnlyList<(Words Name, HotReloadOutcome Outcome)> each)
    {
        if (each is [(_, var only)] && only.Result != HotReloadResult.RestartNeeded)
        {
            return only;
        }
        HotReloadResult result = each.Select(e => e.Outcome.Result).Aggregate(HotReloadOutcome.Worse);
        // Nothing applied says more when Roslyn said why (a stale project's file).
        List<Words> said = [.. each.Where(e => e.Outcome.Result != HotReloadResult.NothingToApply || e.Outcome.Problems.Count > 0 || e.Outcome.KeptInBrowser.Count > 0).Select(e => DebuggingWords.HotReloadOf(e.Name, e.Outcome.Said))];
        return new HotReloadOutcome(result, said.Count == 0 ? HotReload.NothingApplied([]) : said.Aggregate(Clauses.Then))
        {
            Problems = [.. each.SelectMany(e => e.Outcome.Problems).Distinct()],
            Files = [.. each.SelectMany(e => e.Outcome.Files).Distinct(StringComparer.Ordinal)],
            KeptInBrowser = [.. each.SelectMany(e => e.Outcome.KeptInBrowser).Distinct(StringComparer.Ordinal)],
            Modules = [.. each.SelectMany(e => e.Outcome.Modules).Distinct(StringComparer.Ordinal)],
            Methods = each.Sum(e => e.Outcome.Methods),
            Took = each.Aggregate(TimeSpan.Zero, (sum, e) => sum + e.Outcome.Took),
            Restart = [.. each.Where(e => e.Outcome.Result == HotReloadResult.RestartNeeded).Select(e => e.Name.English)],
        };
    }

    /// <summary>The tab a new session takes: with no other program debugged, the place of every tab there is (each has
    /// ended), its console the window's first; else the ended tab of its own program, in its place; else a new one at the
    /// end. A tab taken lets its console go, but the console the new one keeps.</summary>
    private DebugTab Place(string name, bool replace = true, string? attachedAs = null)
    {
        List<DebugTab> tabs = [.. view.Sessions];
        bool alone = !tabs.Any(t => t.IsLive);
        List<DebugTab> taken = alone ? tabs : replace ? [.. tabs.Where(t => t.Name == name)] : [];
        OutputView console = alone ? view.FirstConsole : taken.FirstOrDefault()?.Console ?? view.NewConsole();
        int at = taken.Count > 0 ? tabs.IndexOf(taken[0]) : tabs.Count;
        foreach (DebugTab gone in taken)
        {
            StopFollowing(gone);
            gone.LetGoOfHooks();
            placed.Remove(gone);
            view.Sessions.Remove(gone);
            if (gone.Console != console)
            {
                view.ForgetConsole(gone.Console);
            }
        }
        console.Input = null;
        console.Clear();
        DebugTab tab = new(name, console) { AttachedAs = attachedAs };
        tab.MakesTexts = lines =>
        {
            BuiltTexts texts = new(lines, editors, () => tab.Session?.SymbolsLoaded ?? 0,
                async paths => tab.Session is { Engine: DebugEngine.Managed } session ? await session.BuiltTextsAsync(paths) : [], (path, hashes) => KeptText(path, hashes));
            texts.Found += found => OnTextFound(tab, found.Path, found.Searched);
            return texts;
        };
        view.Sessions.Insert(Math.Min(at, view.Sessions.Count), tab);
        placed.Add(tab);
        TabsChanged?.Invoke(this, EventArgs.Empty);
        return tab;
    }

    /// <summary>Shows a session's tab: its console, its stop's frames and values, the toolbar for its state, and its
    /// execution point in the editor; nothing read of the last tab's stop is asked of again.</summary>
    public Task ChooseAsync(DebugTab tab) => ChooseAsync(tab, say: true);

    /// <summary>Chooses a tab, its state said in the status bar or not (as the chosen program ended, whose end it says).</summary>
    private Task ChooseAsync(DebugTab tab, bool say)
    {
        UiThread.Check();
        if (tab == chosen || disposed || !view.Sessions.Contains(tab))
        {
            return Task.CompletedTask;
        }
        chosen = tab;
        foreach (DebugTab each in view.Sessions)
        {
            each.IsChosen = each == tab;
        }
        TabsChanged?.Invoke(this, EventArgs.Empty);
        view.ShowConsole(tab.Console);
        view.TelemetryChanged();
        NextShown();
        frame = null;
        threadShown = null;
        Stop = null;
        showing = null;
        executionPoint = null;
        stopException = null;
        undescribed = null;
        stoppedOn = null;
        propertyChange = null;
        bindingStop = null;
        bindingFrame = null;
        lastResult = null;
        clearing.Stop();
        editors.CodeEditor.CancelChoices();
        ListFrames([], null, [], null);
        ListValues([]);
        ClearInlineValues();
        UpdateAllMarks();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        if (tab.Session is { } session)
        {
            view.Tree.Load = reference => MembersAsync(session, reference);
            return Show(tab, say);
        }
        FollowTimeline(null);
        view.SetState(tab.HasEnded ? DebugState.Ended : DebugState.Starting);
        view.ShowDetachable(false);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>A tab's ×: its program, still debugged, is ended as a tab another takes the place of is (<see
    /// cref="EndAsync"/>), and the tab goes, another chosen in its place.</summary>
    private async Task CloseTabAsync(DebugTab tab)
    {
        UiThread.Check();
        if (tab.IsLive && tab.Session is { Attached: true } attached && HotReloadChanged(attached))
        {
            Message?.Invoke(this, LetsNoDebuggerGo(tab.Name));
            return;
        }
        if (tab.IsLive)
        {
            await EndAsync(tab, now: true);
        }
        // Its program's output followed from outside goes with it, ended or not, as does its run's dashboard.
        StopFollowing(tab);
        OwnDashboard(tab)?.Dispose();
        int at = view.Sessions.IndexOf(tab);
        if (at < 0 || disposed)
        {
            return;
        }
        tab.LetGoOfHooks();
        placed.Remove(tab);
        view.Sessions.Remove(tab);
        view.ForgetConsole(tab.Console);
        if (tab != chosen)
        {
            TabsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        chosen = null;
        TabsChanged?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        if ((Next() ?? (view.Sessions.Count > 0 ? view.Sessions[Math.Min(at, view.Sessions.Count - 1)] : null)) is { } next)
        {
            await ChooseAsync(next);
            return;
        }
        // None left: the window is as before any session, its first console shown empty.
        view.Clear();
        view.SetState(DebugState.Ended);
        executionPoint = null;
        UpdateAllMarks();
        ClearInlineValues();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The tab to show once the chosen one's program has ended: one paused, else the last that is debugged, a
    /// companion's (a Godot game's GDScript) only once its program's own has ended, as it is chosen only once it stops.</summary>
    private DebugTab? Next() =>
        view.Sessions.FirstOrDefault(t => t.IsLive && t.Session?.State == DebugState.Paused)
        ?? view.Sessions.LastOrDefault(t => t.IsLive && t.Session is not null && t.Companion is not { IsLive: true });

    /// <summary>The sessions Stop ended while they started, whose failed start is said as stopped rather than as a failure.</summary>
    private readonly HashSet<DebugSession> stoppedStarting = [];

    /// <summary>Input for the program, which a session that has ended, or an adapter gone, may never take: its end says so.</summary>
    private static void Send(Task sending) => UnawaitedWork.Dismiss(sending);

    /// <summary>Stop: the chosen program ends, with every copy of it where it is one of a game's copies
    /// (<see cref="DebugTab.Copy"/>), or, with none chosen that is debugged, every one does (Stop All).</summary>
    public Task StopAsync()
    {
        UiThread.Check();
        return chosen is { IsLive: true } tab
            ? (tab.Companion ?? tab) is { Copy: true, Group: { } copies } ? Task.WhenAll([.. view.Sessions.Where(t => t.IsLive && t.Copy && t.Group == copies).Select(StopAsync)]) : StopAsync(tab)
            : StopAllAsync();
    }

    /// <summary>The dashboard a tab's program's logs and traces go to, its run's own (never a companion's, whose plan is its
    /// program's); null for any other.</summary>
    private static Telemetry.RunDashboard? OwnDashboard(DebugTab tab) => tab.Plan?.Dashboard is { } dashboard && dashboard.Name == tab.Name ? dashboard : null;

    /// <summary>Stop All: every program debugged ends, as Stop ends one.</summary>
    public Task StopAllAsync()
    {
        UiThread.Check();
        return Task.WhenAll([.. view.Sessions.Where(t => t.IsLive).Select(StopAsync)]);
    }

    /// <summary>Stops the program a name gives (a run configuration's) while it is debugged, as Stop on its tab does.</summary>
    public Task StopAsync(string name, Func<Words>? says = null)
    {
        UiThread.Check();
        return view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive) is { } tab ? StopAsync(tab, now: false, says)
            : running.FirstOrDefault(r => r.Name == name) is { } run ? run.Session.StopAsync(says: says)
            : Task.CompletedTask;
    }

    public Task StopAsync(DebugTab tab) => StopAsync(tab, now: false);

    /// <summary>Stop on one tab (<see cref="DebugSession.StopAsync"/>, saying what <paramref name="says"/> gives as it asks), or
    /// its end at once with <paramref name="now"/> and while the debugger still waits for its runtime; one it is still attaching
    /// to is let go, running on, as nothing of the session has reached it, as is one another program keeps
    /// (<see cref="DebugTab.StopLetsGo"/>) unless Hot Reload changed it; one Passenger started through another
    /// (<see cref="DebugTab.FollowedStarts"/>) ends with that one, at any point.</summary>
    public async Task StopAsync(DebugTab tab, bool now, Func<Words>? says = null)
    {
        UiThread.Check();
        tab.OpeningStopped = true;
        // What started its program ends first, with all it started, so it starts no other in its place (func, a worker).
        if (tab.FollowedStarts && tab.Following is { } starter)
        {
            ChildProcesses.Kill(starter);
        }
        if (tab.Session is not { State: not DebugState.Ended } session)
        {
            return;
        }
        if (tab.StopLetsGo && session is { Attached: true, State: DebugState.Running or DebugState.Paused } && !HotReloadChanged(session))
        {
            await session.DetachAsync();
            return;
        }
        if (session.State == DebugState.Starting)
        {
            stoppedStarting.Add(session);
            if (session.Attached && !tab.FollowedStarts)
            {
                await session.DetachAsync();
                return;
            }
        }
        await session.StopAsync(now, says);
        // A program the debugger ends takes its run's dashboard down with it, once it has ended.
        OwnDashboard(tab)?.Dispose();
    }

    /// <summary>Ends the programs of these tabs as a start in their place does (<see cref="EndAsync(DebugTab)"/>), done once
    /// each has ended: null, else why one cannot be (<see cref="WhyNotEnded"/>), none ended then.</summary>
    public async Task<Words?> EndAsync(IReadOnlyList<DebugTab> tabs, Func<Words>? says = null)
    {
        UiThread.Check();
        if (tabs.Select(WhyNotEnded).OfType<Words>().FirstOrDefault() is { } kept)
        {
            return kept;
        }
        await Task.WhenAll([.. tabs.Where(t => t.IsLive).Select(t => EndAsync(t, says: says))]);
        return null;
    }

    /// <summary>Why a tab's program is not ended for a start in its place: the debugger attached to it and Hot Reload changed
    /// it, so it can neither be let go (<see cref="LetsNoDebuggerGo"/>) nor be ended unasked.</summary>
    private Words? WhyNotEnded(DebugTab tab) => tab.IsLive && tab.Session is { Attached: true } held && HotReloadChanged(held) ? LetsNoDebuggerGo(tab.Name) : null;

    /// <summary>Ends a tab's program as another session takes its place, or its tab closes, or the folder is left: one the
    /// debugger attached to is let go, running on, as Detach does, unless Hot Reload changed it, whose runtime would then
    /// hold it for good; that one, one it started and one Passenger started through another, stop, as Stop stops them, at once
    /// with <paramref name="now"/> (its tab or its folder closes).</summary>
    private Task EndAsync(DebugTab tab, bool now = false, Func<Words>? says = null) =>
        tab.Session is { Attached: true, State: DebugState.Running or DebugState.Paused } attached && !HotReloadChanged(attached) && !tab.FollowedStarts ? attached.DetachAsync() : StopAsync(tab, now, says);

    /// <summary>The run of services Detach acts on (a container run: whole, its containers left running, or the chosen one of
    /// its services), the window's: whether it takes Detach given where it runs and the session chosen, why it cannot now,
    /// and the letting go; null for none.</summary>
    public RunDetaching? RunDetach { get; set; }

    /// <summary>Why one session's program cannot be let go now, as Detach asks of the chosen one.</summary>
    public Words? WhyNotDetachOf(DebugSession session) => WhyNotDetach(session);

    /// <summary>Detach: the debugger lets go of the program it attached to, which runs on. Null once it has, else why it
    /// could not (nothing attached to).</summary>
    public Task<Words?> DetachAsync() => DetachAsync(Session);

    /// <summary>Detach of one session's program: the chosen tab's by default, else the one given.</summary>
    public async Task<Words?> DetachAsync(DebugSession? session)
    {
        UiThread.Check();
        if ((session == Session ? WhyNotDetach() : WhyNotDetach(session)) is { } why)
        {
            return why;
        }
        await session!.DetachAsync();
        return null;
    }

    /// <summary>Lets go of the program a name gives (a container run's service) that the debugger attached to, in a tab or
    /// quietly for Hot Reload, which runs on; done once it has.</summary>
    public Task DetachAsync(string name)
    {
        UiThread.Check();
        return view.Sessions.FirstOrDefault(t => t.Name == name && t.IsLive)?.Session is { Attached: true } attached ? attached.DetachAsync()
            : running.FirstOrDefault(r => r.Name == name) is { } run ? run.Session.DetachAsync()
            : Task.CompletedTask;
    }

    /// <summary>Why Detach cannot run now: nothing is being debugged, or the debugger started the program, which ends with
    /// its session (its input and output are the adapter's).</summary>
    private Words? WhyNotDetach() => NotLive() ?? WhyNotDetach(Session);

    /// <summary>Why one session's program cannot be let go now: it has ended, the debugger started it, it still starts, or
    /// Hot Reload changed it (<see cref="LetsNoDebuggerGo"/>).</summary>
    private Words? WhyNotDetach(DebugSession? session) => session is not { State: not DebugState.Ended } ? Refusals.NothingDebugged
        : !session.Attached ? DebuggingWords.DebuggerStartedIt
        : TabOf(session) is { FollowedStarts: true } ? DebuggingWords.StarterStartedIt
        : session.State == DebugState.Starting ? StillStarting
        : HotReloadChanged(session) ? LetsNoDebuggerGo((TabOf(session)?.Name ?? running.FirstOrDefault(r => r.Session == session)?.Name) is { } named
            ? Words.Verbatim(named) : session.ProgramNamed)
        : null;

    /// <summary>Why what needs the debugger's hold of the program cannot run while it starts (Stop can).</summary>
    private static Words StillStarting => DebuggingWords.StillTakingHold;

    /// <summary>Ends every session's program and adapter as the IDE closes (<see cref="DebugSession.CloseAsync"/>): one Hot
    /// Reload changed ends, though attached to, as its runtime would hold it for good once let go.</summary>
    public Task CloseAsync()
    {
        UiThread.Check();
        ending = true;
        foreach (DebugTab tab in view.Sessions)
        {
            tab.OpeningStopped = true;
        }
        return Task.WhenAll([.. view.Sessions.Select(t => t.Session is { } session ? session.CloseAsync(letGo: !HotReloadChanged(session)) : Task.CompletedTask),
            .. running.Select(r => r.Session.CloseAsync(letGo: !r.Reload.Updated))]);
    }

    /// <summary>Its folder left with the window open: each program the debugger started is stopped, as Stop stops it, and
    /// each it attached to let go, running on, as the window's close lets it go, but for one Hot Reload changed, which is
    /// stopped (<see cref="EndAsync"/>).</summary>
    public Task LeaveAsync()
    {
        UiThread.Check();
        ending = true;
        return Task.WhenAll([.. view.Sessions.Where(t => t.IsLive).Select(t => EndAsync(t, now: true)), .. running.Select(r => r.Session.StopAsync())]);
    }

    /// <summary>The debugger's actions, on the active editor's caret and the session of the debugger <paramref name="current"/>
    /// gives, the window's session's whichever that is when one runs. Resume with nothing being debugged is the window's
    /// Debug, as F5 is in Visual Studio's keymap.</summary>
    public static void AddActions(ActionRegistry actions, Func<DebugController> current)
    {
        UiThread.Check();
        Add(AppActions.ToggleBreakpoint, ActionTitles.ToggleBreakpoint, (d, c) => d.ToggleAt(c), (d, c) => d.WhyNoBreakpoint(c), new("Run", 2, 0));
        // Taken away once it takes a hit, so it stops (or logs) once.
        Add(AppActions.ToggleTemporaryBreakpoint, ActionTitles.ToggleTemporaryBreakpoint, (d, c) => d.ToggleAt(c, BreakpointStore.MadeTemporary),
            (d, c) => d.WhyNoBreakpoint(c), new("Run", 2, 1));
        // Captures the stack and locals at each hit and lets the program go on.
        Add(AppActions.ToggleSnapshotPoint, ActionTitles.ToggleSnapshotPoint, (d, c) => d.ToggleAt(c, BreakpointStore.MadeSnapshot),
            (d, c) => d.WhyNoBreakpoint(c), new("Run", 2, 2));
        Add(AppActions.ToggleMethodBreakpoint, ActionTitles.ToggleMethodBreakpoint, (d, c) => d.ToggleMethod(c), (_, c) => Refusals.NeedsLines(c) ?? (MethodAtCaret(c) is null ? Refusals.NoMethodAtCaret : null), new("Run", 2, 3));
        Add(AppActions.ToggleBreakpointEnabled, ActionTitles.ToggleBreakpointEnabled, (d, c) => d.ToggleEnabledAt(c), (_, c) => Refusals.NeedsLines(c), new("Run", 2, 4));
        actions.Add(new IdeAction(AppActions.Resume, ActionTitles.Resume, ActionGroups.Debug, c =>
        {
            if (!current().IsDebugging)
            {
                actions.Run(AppActions.Debug, c);
                return;
            }
            IdeErrors.Observe(current().GoOnAsync(asker: c));
        })
        {
            WhyNot = c => current().IsDebugging ? current().NotPaused() : actions.WhyNot(AppActions.Debug, c),
            // From a recorded moment shown, the program goes on from where it stopped.
            TitleIn = _ => current().MomentShown is null ? ActionTitles.Resume : ActionTitles.ResumeFromLiveStop,
            Menus = [new("Run", 1, 0)],
        });
        Add(AppActions.Pause, ActionTitles.Pause, (d, c) => IdeErrors.Observe(d.Session!.PauseAsync()),
            (d, _) => d.NotLive() ?? d.Session!.State switch
            {
                DebugState.Paused => DebuggingWords.PausedAlready,
                DebugState.Starting => StillStarting,
                _ => null,
            }, new("Run", 1, 1));
        // From a recorded moment shown, each step goes through the recording, Step Over as Step Forward, to the live stop past the newest.
        AddStep(AppActions.StepOver, ActionTitles.StepOver, MomentStep.Forward, (session, on) => session.StepOverAsync(on: on), DebuggingWords.StepOverVerb, 2, force: false);
        AddStep(AppActions.StepInto, ActionTitles.StepInto, MomentStep.Into, (session, on) => session.StepIntoAsync(on: on), DebuggingWords.StepIntoVerb, 3, force: false);
        // From a recorded moment shown, the calls recorded at its line, offered as the program's own are.
        Add(AppActions.SmartStepInto, ActionTitles.SmartStepInto, (d, c) => IdeErrors.Observe(d.LiveOrPastAsync(d.SmartStepIntoAsync, d.SmartStepInTimeAsync)),
            (d, _) => d.WhyNotStep() ?? (d.MomentShown is null ? null : d.WhyNotSmartStepInTime()), new("Run", 1, 4));
        AddStep(AppActions.StepOut, ActionTitles.StepOut, MomentStep.Out, (session, on) => session.StepOutAsync(on), DebuggingWords.StepOutVerb, 5, force: false);
        // From a recorded moment shown, to the caret line's next moment ahead in the recording, running nothing.
        AddRunTo(AppActions.RunToCursor, ActionTitles.RunToCursor, 13, force: false);
        Add(AppActions.SetNextStatement, ActionTitles.SetNextStatement, (d, c) => IdeErrors.Observe(d.SetNextStatementAsync(d.Session!, c.File!.Path, c.Caret.Line, d.ThreadChosen)),
            (d, c) => Refusals.NeedsLines(c) ?? d.NotPaused() ?? d.WhyNotNextStatement(d.Session!), new("Run", 1, 14));
        // From a recorded moment shown, the live stop shown again, where the program goes on from.
        Add(AppActions.ShowExecutionPoint, ActionTitles.ShowExecutionPoint, (d, _) =>
        {
            if (d.ShownPast is { Moment: not null })
            {
                IdeErrors.Observe(d.BackToLiveAsync());
                return;
            }
            (string path, int line) = d.executionPoint!.Value;
            d.Navigate?.Invoke(d, (path, new TextPosition(d.Current(path, line), 0)));
        }, (d, _) => d.NotPaused() ?? (d.executionPoint is null && d.ShownPast is not { Moment: not null } ? DebuggingWords.PausedWithoutSource : null), new("Run", 1, 15));
        Add(AppActions.Evaluate, ActionTitles.Evaluate, (d, c) => d.view.FocusEvaluate(c.Symbol ?? string.Empty), (d, _) => d.NotPaused(), new("Run", 1, 16));
        Add(AppActions.AddToWatches, ActionTitles.AddToWatches, (d, c) => IdeErrors.Observe(d.Evaluate(c.Symbol!, watch: true)),
            (d, c) => d.NotPaused() ?? (c.Symbol is { Length: > 0 } ? null : Refusals.NoExpression), null);
        Add(AppActions.QuickEvaluate, ActionTitles.QuickEvaluate, (d, c) => IdeErrors.Observe(d.QuickEvaluateAsync(c)),
            (d, c) => d.NotPaused() ?? (c.File is null ? Refusals.NoFile : c.Symbol is { Length: > 0 } ? null : Refusals.NoExpression), new("Run", 1, 17));
        Add(AppActions.Detach, ActionTitles.Detach, (d, c) => IdeErrors.Observe(d.RunDetach is { } run && run.Takes(c, d.Session) ? run.Detach(c, d.Session) : d.DetachAsync()),
            (d, c) => d.RunDetach is { } run && run.Takes(c, d.Session) ? run.WhyNot(c, d.Session) : d.WhyNotDetach(), new("Run", 0, 15));
        // On an expression pinned to the caret's line already, Unpin from Line: the pin goes.
        actions.Add(new IdeAction(AppActions.PinToLine, ActionTitles.PinToLine, ActionGroups.Debug, c => current().Breakpoints.Pins.Toggle(c.File!.Path, c.Caret.Line, c.Symbol!))
        {
            WhyNot = c => Refusals.NeedsLines(c) ?? (c.Symbol is { Length: > 0 } ? null : Refusals.NoExpression),
            TitleIn = c => c.File is { } file && c.Symbol is { Length: > 0 } expression && current().Breakpoints.Pins.At(file.Path, c.Caret.Line, expression) is not null
                ? ActionTitles.UnpinFromLine : ActionTitles.PinToLine,
            Menus = [new("Run", 1, 18)],
        });
        // Past Just My Code and every breakpoint on the way, where the session's debugger forces steps.
        AddStep(AppActions.ForceStepOver, ActionTitles.ForceStepOver, MomentStep.Forward, (session, on) => session.StepOverAsync(force: true, on), DebuggingWords.StepOverVerb, 24, force: true);
        AddStep(AppActions.ForceStepInto, ActionTitles.ForceStepInto, MomentStep.Into, (session, on) => session.StepIntoAsync(force: true, on), DebuggingWords.StepIntoVerb, 25, force: true);
        AddRunTo(AppActions.ForceRunToCursor, ActionTitles.ForceRunToCursor, 26, force: true);
        // One step back and one forward on the shown method's own lines, as the Debug window's toolbar has them.
        Add(AppActions.StepBack, ActionTitles.StepBack, (d, _) => IdeErrors.Observe(d.SaidAsync(d.StepInTimeAsync(MomentStep.Back))), (d, _) => d.WhyNotStepBack(), new("Run", 1, 7));
        Add(AppActions.StepForward, ActionTitles.StepForward, (d, _) => IdeErrors.Observe(d.SaidAsync(d.StepInTimeAsync(MomentStep.Forward))), (d, _) => d.WhyNotStepForward(),
            new("Run", 1, 8));
        // From a recorded moment, the live stop shown again, as the moment's link and Show Execution Point's keys do.
        Add(AppActions.ShowLiveStop, ActionTitles.ShowLiveStop, (d, _) => IdeErrors.Observe(d.BackToLiveAsync()),
            (d, _) => d.NotPaused() ?? (d.ShownPast is { Moment: not null } ? null : Refusals.LiveStop), null);
        // At a stop on an exception, back to its throw and to the call it was thrown in, as the exception's offer has them.
        Add(AppActions.StepBackToThrow, ActionTitles.StepBackToThrow, (d, _) => IdeErrors.Observe(d.SaidAsync(d.StepBackToThrowAsync(call: false))),
            (d, _) => d.WhyNotStepBackToThrow(call: false), null);
        Add(AppActions.StepBackToThrowingCall, ActionTitles.StepBackToThrowingCall, (d, _) => IdeErrors.Observe(d.SaidAsync(d.StepBackToThrowAsync(call: true))),
            (d, _) => d.WhyNotStepBackToThrow(call: true), null);
        // Every breakpoint stays as it is, and none stops the program until it is chosen again.
        actions.Add(new IdeAction(AppActions.MuteBreakpoints, ActionTitles.MuteBreakpoints, ActionGroups.Debug, _ => current().Breakpoints.SetMuted(!current().Breakpoints.Muted))
        {
            Menus = [new("Run", 2, 7)],
            IsChecked = _ => current().Breakpoints.Muted,
        });
        // The setting, which every program debugged takes as it runs.
        actions.Add(new IdeAction(AppActions.JustMyCode, ActionTitles.JustMyCode, ActionGroups.Debug, _ => current().JustMyCodeAsked?.Invoke(current(), !current().JustMyCode))
        {
            Sets = nameof(Passenger.App.Settings.AppSettings.JustMyCode),
            Menus = [new("Run", 1, 27)],
            IsChecked = _ => current().JustMyCode,
        });

        void Add(string id, Words title, Action<DebugController, ActionContext> run, Func<DebugController, ActionContext, Words?> whyNot, MenuPlace? menu) =>
            actions.Add(new IdeAction(id, title, ActionGroups.Debug, c => run(current(), c)) { WhyNot = c => whyNot(current(), c), Menus = menu is null ? [] : [menu] });

        // A step and its forced kin, one way: a forced one refused, live, where the session's debugger forces none.
        void AddStep(string id, Words title, MomentStep step, Func<DebugSession, int?, Task> live, Words verb, int place, bool force) =>
            Add(id, title, (d, _) => IdeErrors.Observe(d.StepAsync(step, live, verb)),
                (d, _) => d.WhyNotStep() ?? (force && d.MomentShown is null ? d.Session!.ForcesWhyNot : null), new("Run", 1, place));

        // Run to Cursor and Force Run to Cursor, one way, as the steps are.
        void AddRunTo(string id, Words title, int place, bool force) =>
            Add(id, title, (d, c) => IdeErrors.Observe(d.RunToCursorAsync(c, force)), (d, c) => Refusals.NeedsLines(c) ?? d.NotPaused()
                ?? (d.MomentShown is null ? (force ? d.Session!.ForcesWhyNot : null) ?? d.Session!.RunToWhyNot(c.File!.Path) : d.WhyNotRunToInTime(c.File!.Path, c.Caret.Line)),
                new("Run", 1, place));
    }

    /// <summary>The frame chosen in the past stop shown, which its mark stands at.</summary>
    private DapStackFrame? pastFrame;

    /// <summary>The XAML attribute the caret is on (Avalonia's, or a WPF page's), whose own breakpoint Toggle Breakpoint sets,
    /// with where its name begins; null elsewhere.</summary>
    public static (string Name, TextPosition At)? AttributeAtCaret(ActionContext context) =>
        context.File is { } file && XamlBreakpoints.Takes(file.Path)
            ? XamlBreakpoints.AttributeAt(file.Text.Snapshot, file.Text.Snapshot.GetOffset(context.Caret))
            : null;

    /// <summary>The C# method whose declaration holds the caret, which Toggle Method Breakpoint sets a breakpoint on; null
    /// elsewhere.</summary>
    public static MethodBreakpoints.Method? MethodAtCaret(ActionContext context) =>
        context.File?.Syntax?.Current is { } parsed && ReferenceEquals(parsed.Text, context.File.Text.Snapshot)
            ? MethodBreakpoints.At(parsed, parsed.Text.GetOffset(context.Caret))
            : null;

    /// <summary>Toggle Method Breakpoint at the caret: the breakpoint on the method's declaration taken away, else one set at
    /// once as its file names the method, then named again as the C# server reads the aliases its parameters name (its
    /// project's global ones among them) where it has the file, as the debugger matches them.</summary>
    private void ToggleMethod(ActionContext context)
    {
        OpenDocument file = context.File!;
        MethodBreakpoints.Method method = MethodAtCaret(context)!.Value;
        if ((Breakpoints.FindMethod(method.Name) ?? Breakpoints.MethodsIn(file.Path).FirstOrDefault(m => m.Line == method.Line)) is { } set)
        {
            Breakpoints.Remove(set);
            return;
        }
        MethodBreakpoint added = Breakpoints.AddMethod(method.Name, file.Path, method.Line);
        if (ServerOf(file) is { } lsp && file.Syntax?.Current is { } parsed && ReferenceEquals(parsed.Text, file.Text.Snapshot))
        {
            IdeErrors.Observe(NameByServerAsync(lsp, parsed, parsed.Text.GetOffset(context.Caret), added));
        }
    }

    /// <summary>A method breakpoint just set named again with the aliases its parameters name as the server reads them, while it
    /// stands as set.</summary>
    private async Task NameByServerAsync(Lsp.LspDocument lsp, ParsedText parsed, int caret, MethodBreakpoint set)
    {
        if (MethodBreakpoints.At(parsed, caret) is not { } method || await lsp.ParameterAliasesAsync(method.Parameters) is not { Count: > 0 } aliases
            || MethodBreakpoints.At(parsed, caret, aliases.ToDictionary(a => a.Name, a => a.Target, StringComparer.Ordinal)) is not { } named
            || named.Name == set.Name || !Breakpoints.Methods.Contains(set))
        {
            return;
        }
        Breakpoints.Remove(set);
        Breakpoints.AddMethod(named.Name, set.Path, set.Line);
    }

    /// <summary>The C# lambda the caret is in whose body begins on the caret's line after its code does
    /// (<see cref="LambdaBreakpoints.At"/>), whose own breakpoint Toggle Breakpoint sets; null elsewhere.</summary>
    public static LambdaBreakpoints.Lambda? LambdaAtCaret(ActionContext context) =>
        context.File?.Syntax?.Current is { } parsed ? LambdaBreakpoints.At(parsed, parsed.Text.GetOffset(context.Caret)) : null;

    /// <summary>The breakpoint inside a lambda of an open C# file, if one is set.</summary>
    public LineBreakpoint? OnLambda(OpenDocument file, LambdaBreakpoints.Lambda lambda) =>
        file.Syntax?.Current is { } parsed ? LambdaBreakpoints.SetOn(Breakpoints.In(file.Path), parsed, lambda) : null;

    /// <summary>Sets a breakpoint inside a lambda of an open C# file, at its body's column, of a kind where
    /// <paramref name="kind"/> makes one, or removes the one there; the line's own and its other lambdas' stay.</summary>
    public void ToggleLambda(OpenDocument file, LambdaBreakpoints.Lambda lambda, Action<LineBreakpoint>? kind = null)
    {
        if (OnLambda(file, lambda) is { } existing)
        {
            Breakpoints.Remove(existing);
            return;
        }
        TextSnapshot text = file.Text.Snapshot;
        int line = text.GetLineFromOffset(lambda.Body);
        Breakpoints.Set(file.Path, line, column: lambda.Body - text.GetLineStart(line), kind: kind);
    }

    /// <summary>Why no breakpoint can be set at the caret: no line stands there, or no program stops in the file.</summary>
    public Words? WhyNoBreakpoint(ActionContext context) => Refusals.NeedsLines(context) ?? WhyNoBreakpoint(context.File!, context.Caret.Line);

    /// <summary>Why no breakpoint can be set on a line of a file: no program stops in a file of its kind
    /// (<see cref="Languages.Language.HoldsBreakpoints"/>); null where one can, or stands there already, to be taken away.</summary>
    public Words? WhyNoBreakpoint(OpenDocument document, int line) => document.Language.HoldsBreakpoints || Breakpoints.On(document.Path, line).Count > 0
        ? null : Refusals.NoCodeToStopIn(document.Language.Name);

    /// <summary>A breakpoint toggled where the caret stands, every toggle's one place, of a kind where <paramref name="kind"/>
    /// makes one (temporary, a snapshot point): on an Avalonia XAML attribute the attribute's own, stopping as that property is
    /// set; in a C# lambda written after its line's statement begins the lambda's own, stopping each time it runs; else the line's.</summary>
    public void ToggleAt(ActionContext context, Action<LineBreakpoint>? kind = null)
    {
        if (AttributeAtCaret(context) is { } attribute)
        {
            Breakpoints.ToggleAttribute(context.File!.Path, attribute.At.Line, attribute.Name, attribute.At.Column, kind);
        }
        else if (LambdaAtCaret(context) is { } lambda)
        {
            ToggleLambda(context.File!, lambda, kind);
        }
        else
        {
            Breakpoints.ToggleKind(context.File!.Path, context.Caret.Line, kind);
        }
    }

    /// <summary>The breakpoint an action at the caret is about, Edit's and Enable's one place: in an XAML attribute or a C# lambda
    /// its own, else the line's own, a part's on it, or the method's declared there; null with none, a lambda's its own alone.</summary>
    public CodeBreakpoint? BreakpointAt(ActionContext context)
    {
        string path = context.File!.Path;
        if (AttributeAtCaret(context) is { } attribute && Breakpoints.OnAttribute(path, attribute.At.Line, attribute.Name, attribute.At.Column) is { } set)
        {
            return set;
        }
        return LambdaAtCaret(context) is { } lambda ? OnLambda(context.File, lambda) : Breakpoints.On(path, context.Caret.Line).FirstOrDefault();
    }

    /// <summary>Turns the breakpoint at the caret off or back on, in a lambda with none of its own the line's; with none there, sets
    /// one where Toggle Breakpoint would.</summary>
    private void ToggleEnabledAt(ActionContext context)
    {
        if ((BreakpointAt(context) ?? Breakpoints.On(context.File!.Path, context.Caret.Line).FirstOrDefault()) is { } there)
        {
            Breakpoints.ToggleEnabled(there);
        }
        else
        {
            ToggleAt(context);
        }
    }

    /// <summary>The edits made while the program was paused, applied before it steps or resumes: false when the program
    /// restarted for them, or is no longer paused, and so is not to be set going.</summary>
    public async Task<bool> ApplyBeforeResumingAsync(DebugSession session)
    {
        if (HotReload is { Changed: true } && WhyNotApply() is null && session.State == DebugState.Paused)
        {
            // An apply waiting on the program's answer is through only once it goes on: the edits since apply after it.
            if (applying is not null && Reloaded?.App is { AwaitsRunning: true })
            {
                IdeErrors.Observe(ApplyAsync(Debugged(), SettingsRestart));
                return true;
            }
            if ((await ApplyAsync(Debugged(), SettingsRestart)).Restarted)
            {
                return false;
            }
            // Its own state alone: another program's stop may have taken the window meanwhile, and this one still goes on.
            if (session.State != DebugState.Paused)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Why a step cannot go now: nothing is being debugged, or the program runs.</summary>
    private Words? NotPaused() => view.NotPaused();

    /// <summary>Why no step goes on from the stop now: the program is not paused, its debugger steps on from no stop of the
    /// kind it is at (a Godot script error's), or it steps the thread stopped alone and another is chosen.</summary>
    private Words? NotSteppable() => NotPaused() ?? Session!.NoSteps
        ?? (Session.Engine != DebugEngine.Managed && ThreadChosen != Session.StoppedThread ? Refusals.StepsStoppedThreadAlone : null);

    /// <summary>Why the chosen session takes no action now: nothing is being debugged, or the tab chosen is one that ended.</summary>
    private Words? NotLive() => view.NotLive();

    /// <summary>A page debugged in the browser failed, its error in its tab's console, which nobody has in sight: said once,
    /// until the error is seen.</summary>
    public event EventHandler<DebugTab>? PageFailed;

    private void OnPageFailed(DebugTab tab)
    {
        UiThread.Check();
        if (disposed || !view.Sessions.Contains(tab) || tab.HasUnseenFailure || tab == chosen && view.ConsoleInSight)
        {
            return;
        }
        tab.HasUnseenFailure = true;
        PageFailed?.Invoke(this, tab);
    }

    /// <summary>A tab's console came in sight, its page's failure with it.</summary>
    private void SeeFailure()
    {
        if (chosen is { HasUnseenFailure: true } seen && view.ConsoleInSight)
        {
            seen.HasUnseenFailure = false;
        }
    }

    /// <summary>The tabs of a session's run: its own, its other half's (a page's in the browser), and those of the programs its
    /// configuration started with it.</summary>
    public IReadOnlyList<DebugTab> RunOf(DebugSession session) => TabOf(session) is not { } tab ? []
        : [tab, .. view.Sessions.Where(other => other != tab && (other.Companion == tab || tab.Companion == other || tab.Group is { } group && other.Group == group))];

    /// <summary>The person's Resume Program let a paused program run on, its session.</summary>
    public event EventHandler<DebugSession>? Resumed;

    /// <summary>Resume Program: the program runs on from the stop, told (<see cref="Resumed"/>) where the person asked.</summary>
    private async Task GoOnAsync(ActionContext asker)
    {
        bool persons = !asker.ByAgent && !AgentAsks.Inputting;
        DebugSession? going = Session;
        await ResumeAsync((session, _) => session.ContinueAsync(), DebuggingWords.ResumeVerb);
        if (persons && going is { State: DebugState.Running } && !going.AgentDrives)
        {
            Resumed?.Invoke(this, going);
        }
    }

    /// <summary>Sets the paused program going as an action asks, shown running at once, from its stop whatever past stop is
    /// shown (which it says); one the debugger refuses shows the stop again, and the reason in the status bar. Edits made
    /// while it was paused are applied first: one that needs a restart restarts it (or asks, as Settings says); one that
    /// does not compile is left, and the program goes on in the code it has, never stranded. <paramref name="resume"/> is
    /// given the thread chosen as it was asked (<see cref="ThreadChosen"/>), which a step moves.</summary>
    private async Task ResumeAsync(Func<DebugSession, int?, Task> resume, Words action)
    {
        SayGoingOnFromLive();
        int? on = askedOn = ThreadChosen;
        asked = (action.English, System.Diagnostics.Stopwatch.GetTimestamp());
        if (Session is not { } session || !await ApplyBeforeResumingAsync(session))
        {
            return;
        }
        try
        {
            await resume(session, on);
        }
        catch (DapException error) when (session == Session && session.State != DebugState.Ended)
        {
            Message?.Invoke(this, DebuggingWords.CouldNotGoOn(action, error.Why));
        }
        catch (DapException)
        {
            // The session ended meanwhile, which says why itself.
        }
    }

    /// <summary>Smart Step Into: the calls of the line the chosen thread is paused at, in the order they run, offered in
    /// its editor (each filled, the chosen one boxed, in the colour scheme's colours) to step straight into: the arrow keys
    /// or Tab move the choice, Enter or a click takes it, Escape leaves it. One call is stepped into at once; with none, it
    /// is Step Into, as on a .feature file's step, whose one call is its step definition.</summary>
    private async Task SmartStepIntoAsync()
    {
        UiThread.Check();
        if (Session is not { State: DebugState.Paused } session || FramesChosen is not [var top, ..] || top.Source?.Path is not { } source
            || Bdd.FeatureChecks.IsFeature(source))
        {
            await ResumeAsync((session, on) => session.StepIntoAsync(on: on), DebuggingWords.StepIntoVerb);
            return;
        }
        int stop = shown;
        string path = PathNames.Canonical(source);
        IReadOnlyList<StepInTarget> targets;
        try
        {
            targets = await session.StepInTargetsAsync(top, editors.ParseOptions(path));
        }
        catch (DapException error)
        {
            Message?.Invoke(this, DebuggingWords.SmartStepIntoFailed(error.Why));
            return;
        }
        if (stop != shown || disposed)
        {
            return;
        }
        Navigate?.Invoke(this, (path, Current(path, top)));
        CodeEditor editor = editors.CodeEditor;
        List<(StepInTarget Target, TextRange Range)> placed = editors.Active?.FilePath == path ? Placed(targets, path, editor.Document.Snapshot) : [];
        if (placed.Count <= 1)
        {
            // Nothing to choose between: the one call there is, else Step Into.
            await ResumeAsync((session, on) => placed.Count == 1 ? session.StepIntoTargetAsync(placed[0].Target.Id, on) : session.StepIntoAsync(on: on), DebuggingWords.StepIntoVerb);
            return;
        }
        editor.Focus();
        editor.OfferChoices([.. placed.Select(p => p.Range)], chosen =>
        {
            if (chosen is int index && Session == session && session.State == DebugState.Paused && stop == shown)
            {
                IdeErrors.Observe(ResumeAsync((paused, on) => paused.StepIntoTargetAsync(placed[index].Target.Id, on), DebuggingWords.SmartStepIntoVerb));
            }
        });
        // The editor's keys of a choice (CodeEditor.Choices), as the keymap in force gives them, or their names where it gives none.
        Words next = ActionTips.Keys(EditorActions.Indent) ?? EditorActionTitles.Indent;
        Words take = ActionTips.Keys(EditorActions.NewLine) ?? EditorActionTitles.NewLine;
        Words leave = ActionTips.Keys(EditorActions.Escape) ?? EditorActionTitles.Escape;
        Message?.Invoke(this, DebuggingWords.SmartStepIntoChoose(next, take, leave));
    }

    /// <summary>Where each target is in a file's text as it is now (from the built lines), those placed on one line each.</summary>
    private List<(StepInTarget, TextRange)> Placed(IReadOnlyList<StepInTarget> targets, string path, TextSnapshot text)
    {
        List<(StepInTarget, TextRange)> placed = [];
        foreach (StepInTarget target in targets)
        {
            if (target is not { Line: int line, Column: int column, EndLine: int endLine, EndColumn: int endColumn })
            {
                continue;
            }
            TextPosition from = lines?.ToCurrent(path, line - 1, column - 1) ?? new TextPosition(line - 1, column - 1);
            TextPosition to = lines?.ToCurrent(path, endLine - 1, endColumn - 1) ?? new TextPosition(endLine - 1, endColumn - 1);
            if (from.Line != to.Line || from.Line < 0 || from.Line >= text.LineCount)
            {
                continue;
            }
            LineSpan row = text.GetLine(from.Line);
            if (from.Column > row.Length || to.Column > row.Length || to.Column <= from.Column)
            {
                continue;
            }
            placed.Add((target, TextRange.FromBounds(row.Start + from.Column, row.Start + to.Column)));
        }
        return placed;
    }

    /// <summary>Why Set Next Statement goes nowhere in a paused session: a recorded moment is shown (only the live stop
    /// takes it), or its debugger cannot move where it goes on; null where it goes.</summary>
    private Words? WhyNotNextStatement(DebugSession session) => session == Session && ShownPast is { Moment: not null } ? Refusals.NextStatementAtLiveStop
        : session.MovesNextStatement ? null : Refusals.NoNextStatement;

    /// <summary>Run to Cursor, or Force Run to Cursor: from the live stop the program's own; from a recorded moment shown,
    /// through the recording, running nothing.</summary>
    private Task RunToCursorAsync(ActionContext context, bool force) => LiveOrPastAsync(
        () => ResumeAsync((session, _) => session.RunToWhyNot(context.File!.Path, context.Caret.Line) is { } why ? throw new DapException(DapCommands.Continue, why)
            : session.RunToCursorAsync(context.File!.Path, context.Caret.Line, force), DebuggingWords.RunToCursorVerb),
        () => RanToInTimeAsync(context.File!.Path, context.Caret.Line));

    /// <summary>Set Next Statement: a paused thread (<paramref name="on"/>, the one stopped where none is given) goes on from a line
    /// (from zero) of the method it is in, skipping or repeating what lies between, the edits made while it was paused applied first;
    /// null when it went, else why not.</summary>
    public async Task<Words?> SetNextStatementAsync(DebugSession session, string path, int line, int? on = null)
    {
        UiThread.Check();
        Words? problem = null;
        try
        {
            if (session == Session && ShownPast is { Moment: not null })
            {
                problem = Refusals.NextStatementAtLiveStop;
            }
            else if ((on ?? session.StoppedThread) is not int thread)
            {
                problem = DebuggingWords.NoThreadPaused;
            }
            else if (!session.MovesNextStatement)
            {
                problem = Refusals.NoNextStatement;
            }
            else if (session == Session && !await ApplyBeforeResumingAsync(session))
            {
                problem = DebuggingWords.NoThreadPaused;
            }
            else if (TabOf(session)?.Lines is { } built && !built.IsBuilt(path, line))
            {
                problem = DebuggingWords.LineNotBuilt;
            }
            else if (await session.GotoTargetAsync(thread, path, line) is not { } target)
            {
                problem = DebuggingWords.LineNotInPausedMethod((line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                await session.GotoAsync(thread, target);
            }
        }
        catch (DapException error)
        {
            problem = error.Why;
        }
        if (problem is not null)
        {
            Message?.Invoke(this, DebuggingWords.SetNextStatementFailed(problem));
        }
        return problem;
    }

    /// <summary>A file opened in a tab: its breakpoints, and the stop shown in it, follow its edits, and its gutter shows them.</summary>
    public void Attach(OpenDocument document)
    {
        UiThread.Check();
        EventHandler<DocumentChangedEventArgs> follow = (_, change) =>
        {
            // The built lines first, each session's: a breakpoint's move asks them what it now asks of the debugger.
            bool code = change.Edits.Count > 0 && IsCode(document.Path);
            foreach (DebugTab tab in view.Sessions)
            {
                tab.Lines?.Follow(document.Path, change);
                if (code && tab is { HotReload: { } reload, IsLive: true })
                {
                    reload.Edited(document.Path, change.Before);
                }
            }
            foreach (BuiltEdits pending in building)
            {
                pending.Lines.Follow(document.Path, change);
                if (code)
                {
                    pending.Reload?.Edited(document.Path, change.Before);
                }
            }
            foreach (RunningReload run in running)
            {
                run.Lines.Follow(document.Path, change);
                if (code)
                {
                    run.Reload.Edited(document.Path, change.Before);
                }
            }
            if (code)
            {
                FollowWaiting();
            }
            Breakpoints.Follow(document.Path);
            FollowLambdas(document);
            FollowStop(document, change);
            if (Breakpoints.In(document.Path).Any(b => b.OnPart))
            {
                // An attribute's or a lambda's tint goes where it now is, which an edit inside its line moves.
                UpdateMarks(document);
            }
        };
        following[document] = follow;
        foreach (DebugTab tab in view.Sessions)
        {
            tab.Lines?.CarryTo(document.Path, document.Text.Snapshot);
        }
        CarryClosed(document.Path, document.Text.Snapshot);
        closed.Remove(document.Path);
        Breakpoints.Attach(document.Path, document.Text);
        document.Text.Changed += follow;
        document.Saved += OnSaved;
        FollowLambdas(document);
        UpdateMarks(document);
        if (Breakpoints.Pins.In(document.Path).Count > 0)
        {
            // Not yet among the editors' documents as it opens.
            IdeErrors.Observe(ShowPinsAsync([document]));
        }
    }

    /// <summary>The breakpoints of every kind the programs debugged will not stop at, as Problems lists them: each at its line
    /// where it has one, with why and how to put it right (<see cref="BreakpointStates.Problem"/>); none while nothing is debugged.</summary>
    public IReadOnlyList<Problem> BreakpointProblems()
    {
        UiThread.Check();
        bool debugging = IsDebugging;
        List<Problem> problems = [];
        foreach (Breakpoint breakpoint in Breakpoints.Everything)
        {
            if (BreakpointStates.Problem(breakpoint, debugging, Breakpoints.Muted) is not { } why)
            {
                continue;
            }
            // A line's is named by its place, any other by its name beside why.
            (string? path, int line) = breakpoint switch
            {
                LineBreakpoint on => (on.Path, on.Line),
                MethodBreakpoint method => (method.Path, method.Line),
                _ => (null, 0),
            };
            Words problem = breakpoint is LineBreakpoint ? why : DebuggingWords.BreakpointProblemOf(why, breakpoint.Named);
            problems.Add(new Problem(ProblemSeverity.Warning, problem.English, null, path, new TextPosition(line, 0), null) { Worded = problem });
        }
        return problems;
    }

    /// <summary>How a breakpoint shows and is said wherever it is (<see cref="BreakpointLook"/>), as the debuggers and Mute have it now,
    /// one on a C# line no code runs on by its open file's parse.</summary>
    public BreakpointLook LookOf(Breakpoint breakpoint)
    {
        UiThread.Check();
        return BreakpointStates.LookOf(breakpoint, IsDebugging, Breakpoints.Muted, IsDebugging || breakpoint is not LineBreakpoint line ? null : BreakpointStates.UnrunAt(ParsedNow(line.Path), line));
    }

    /// <summary>An open file's parse as its text stands, which tells a line no code runs on; null while it is not that text's.</summary>
    private Passenger.Languages.CSharp.ParsedText? ParsedNow(string path) =>
        editors.Find(path) is { } open && open.Syntax?.Current is { } current && ReferenceEquals(current.Text, open.Text.Snapshot) ? current : null;

    /// <summary>What the gutter's hover says of the breakpoints on a line (from zero) of a file: each one's state and what it
    /// carries (<see cref="BreakpointStates"/>), in the person's language as the hover opens; null for a line with none.</summary>
    public IReadOnlyList<string>? GutterWords(string path, int line)
    {
        UiThread.Check();
        List<Words> words = [];
        foreach (CodeBreakpoint breakpoint in Breakpoints.On(path, line))
        {
            if (breakpoint is MethodBreakpoint)
            {
                words.Add(breakpoint.Named);
            }
            words.AddRange(LookOf(breakpoint).Said);
        }
        return words.Count == 0 ? null : [.. words.Select(w => w.Shown)];
    }

    /// <summary>Makes an open C# file's breakpoints whose lambdas are gone from its text as it stands their lines' own
    /// (<see cref="LambdaBreakpoints.Gone"/>).</summary>
    private void FollowLambdas(OpenDocument document)
    {
        if (Breakpoints.In(document.Path).Any(b => b.Column is not null) && document.Syntax?.Current is { } parsed
            && ReferenceEquals(parsed.Text, document.Text.Snapshot))
        {
            Breakpoints.ToLines(document.Path, (line, column) => LambdaBreakpoints.Gone(parsed, line, column));
        }
    }

    /// <summary>Makes the breakpoints whose lambdas are gone from closed C# files, as the disk has them, their lines' own, each
    /// file read and parsed off the window's thread, so a session is sent no column that nothing holds.</summary>
    private async Task FollowClosedLambdasAsync()
    {
        foreach (string path in Breakpoints.Files.Where(p => editors.Find(p) is null && Breakpoints.In(p).Any(b => b.Column is not null)).ToList())
        {
            if (await LambdaBreakpoints.ParsedAsync(editors, path) is { } parsed && !disposed)
            {
                Breakpoints.ToLines(path, (line, column) => LambdaBreakpoints.Gone(parsed, line, column));
            }
        }
    }

    public void Detach(OpenDocument document)
    {
        UiThread.Check();
        if (following.Remove(document, out EventHandler<DocumentChangedEventArgs>? follow))
        {
            document.Text.Changed -= follow;
            document.Saved -= OnSaved;
            Breakpoints.Detach(document.Path);
            differing.Remove(document);
            // Changes not saved go with it.
            foreach (DebugTab tab in view.Sessions)
            {
                tab.Lines?.CarryTo(document.Path, document.Text.Saved);
            }
            if (IsDebugging && document.HoldsText && Breakpoints.In(document.Path).Count > 0)
            {
                closed[document.Path] = document.Text.Saved;
                if (document.IsModified)
                {
                    Breakpoints.Carry(document.Path, document.Text.Snapshot.ToString(), document.Text.Saved.ToString());
                }
            }
        }
    }

    /// <summary>Whether a save of the person's applies the edits waiting, and XAML an agent or another program wrote goes in by
    /// itself (Settings' Apply changes to the running program when you save).</summary>
    public Func<bool> HotReloadOnSave { get; init; } = () => false;

    /// <summary>What saves asked for, applied once the saves of one Save All are done: of the programs run with Hot Reload, of all
    /// that is debugged as the person saved, and of the XAML alone of what is.</summary>
    private (bool Run, bool Persons, bool Markup) saved;

    /// <summary>A file written, by whatever save: a program run with Hot Reload takes it, as one under dotnet watch does, and an
    /// agent's XAML, which it wrote whole, goes in by itself. Nothing else is applied before the person saves.</summary>
    private void OnSaved(object? sender, EventArgs e)
    {
        bool markup = Mcp.AgentCall.Current is not null && HotReloadOnSave() && sender is OpenDocument written && LiveTree.XamlHotReload.Reaches(written.Path);
        ApplySoon(running.Any(r => r.Reload.Changed || (markup && r.App?.Xaml is { Changed: true })), false, markup && MarkupTakers().Any());
    }

    /// <summary>XAML files written on disk while not open, which the apps debugged took as edits: applied to them at once.</summary>
    public void XamlWritten()
    {
        UiThread.Check();
        ApplySoon(HotReloadOnSave() && running.Any(r => r.App?.Xaml is { Changed: true }), false, HotReloadOnSave() && MarkupTakers().Any());
    }

    /// <summary>The person saved: every program run or debugged takes the edits that wait for it.</summary>
    public void SavedByPerson()
    {
        UiThread.Check();
        ApplySoon(running.Any(TakesSaved), CodeTakers().Any() || MarkupTakers().Any(), false);
    }

    /// <summary>Whether a save of the person's would bring any program an edit.</summary>
    public bool TakesSave => HotReloadOnSave() && (running.Any(TakesSaved) || CodeTakers().Any() || MarkupTakers().Any());

    private static bool TakesSaved(RunningReload run) => run.Reload.AsksAtSave || run.App?.Xaml is { AsksAtSave: true };

    /// <summary>The programs debugged with edits a save is to ask for: each debugged with Hot Reload, chosen or not.</summary>
    private IEnumerable<DebugTab> CodeTakers() => view.Sessions.Where(t => t is { IsLive: true, HotReload: { WhyNot: null, AsksAtSave: true }, Session.State: not DebugState.Starting });

    private IEnumerable<DebugTab> MarkupTakers() => view.Sessions.Where(t => t is { IsLive: true, App.Xaml.AsksAtSave: true });

    private void ApplySoon(bool run, bool persons, bool markup)
    {
        if (!run && !persons && !markup)
        {
            return;
        }
        bool posted = saved != (false, false, false);
        saved = (saved.Run || run, saved.Persons || persons, saved.Markup || markup);
        if (posted)
        {
            return;
        }
        DebugSession? before = Session;
        Dispatcher.UIThread.Post(() =>
        {
            (bool Run, bool Persons, bool Markup) asked = saved;
            saved = (false, false, false);
            if (!disposed && Session == before)
            {
                IdeErrors.Observe(ApplySavedAsync(asked.Run, asked.Persons, asked.Markup));
            }
        });
    }

    /// <summary>Applies what saves asked for: to the programs run with Hot Reload first, restarted where they must be as dotnet
    /// watch restarts its own, then to those debugged, which no save restarts.</summary>
    private async Task ApplySavedAsync(bool run, bool persons, bool markup)
    {
        if (run)
        {
            await ApplyAsync([.. running], SettingsRestart, asked: persons ? HotReloadAsk.Saved : HotReloadAsk.Written);
        }
        if (persons && !disposed && CodeTakers().ToList() is { Count: > 0 } code)
        {
            await ApplyAsync(code, null, asked: HotReloadAsk.Saved);
        }
        if ((persons || markup) && !disposed && MarkupTakers().ToList() is { Count: > 0 } left)
        {
            await ApplyAsync(left, null, xamlOnly: true, persons ? HotReloadAsk.Saved : HotReloadAsk.Written);
        }
    }

    /// <summary>Apply Hot Reload Changes: the programs run with Hot Reload through the debugger take the edits whenever
    /// they have any (or nothing else would take them), whatever else is debugged, and the chosen session debugged with Hot
    /// Reload takes them too; each that needs it restarts as <paramref name="restart"/> says (the window's:
    /// <see cref="SettingsRestart"/>). Answers what each came to.</summary>
    public Task<HotReloadApplied> ApplyAllAsync(HotReloadRestart restart)
    {
        UiThread.Check();
        bool debugged = HotReload is not null && WhyNotApply() is null;
        return ApplyAsync([.. running.Count > 0 && (!debugged || running.Any(r => r.Reload.Changed)) ? running : [], .. Debugged()], restart);
    }

    /// <summary>What is shown now: the stop, and the past stop in its place where one is, so what an await brings back once
    /// either has changed is dropped.</summary>
    private (int Stop, TakenSnapshot? Past) Showing => (shown, view.ShownSnapshot);

    /// <summary>The value of the expression under the pointer while paused (a.b.c up to the word hovered) in the chosen frame of
    /// the stop shown, for the hover card: the live stop's evaluated, its row written and opening as the Variables view's rows
    /// are (<see cref="HoverValues"/>), a past stop's read from what that holds (<see cref="PastHover"/>). Null when there is
    /// none, it does not evaluate or the frame cannot see the place hovered (<see cref="SeesAsync"/>), where nothing is asked
    /// of the program. The card goes with the stop.</summary>
    public async Task<CSharp.DebuggerHover?> HoverAt(int offset, CancellationToken cancellation)
    {
        UiThread.Check();
        if (frame is not { } at || at is LiveFrame && Session is not { State: DebugState.Paused } || editors.Active is not { } file
            || (Bdd.FeatureChecks.IsFeature(file.Path) ? PlaceholderAt(editors.CodeEditor.Document.Snapshot, offset) : ExpressionAt(editors.CodeEditor.Document.Snapshot, offset))
                is not { } expression)
        {
            return null;
        }
        (int Stop, TakenSnapshot? Past) asked = Showing;
        int line = editors.CodeEditor.Document.Snapshot.GetLineFromOffset(offset);
        CancellationToken gone = stopShown.Token;
        TokenKind kind = KindAt(offset);
        try
        {
            if (!await SeesAsync(at, file, offset, expression) || asked != Showing)
            {
                return null;
            }
            if (at is not LiveFrame live)
            {
                return asked.Past is { } past ? await PastHover(past, at, expression, file, line, kind, gone) : null;
            }
            DebugSession session = Session!;
            EvaluateResponse value = await session.EvaluateAsync(expression, live, EvaluateContexts.Hover).WaitAsync(cancellation);
            if (asked != Showing)
            {
                return null;
            }
            return new CSharp.DebuggerHover(expression)
            {
                Values = HoverValues(session, live, asked.Stop, expression, value, pinTo: (file.Path, line)),
                Gone = gone,
            };
        }
        catch (DapException)
        {
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>What the file shown colours a place as: what the server says it names, once it has.</summary>
    private TokenKind KindAt(int offset)
    {
        TextSnapshot text = editors.CodeEditor.Document.Snapshot;
        int at = Math.Clamp(offset, 0, Math.Max(0, text.Length - 1));
        return editors.CodeEditor.Highlighter?.GetSpans(text, at, Math.Min(1, text.Length)).LastOrDefault(s => s.Start <= at && at < s.Start + s.Length).Kind ?? TokenKind.Text;
    }

    /// <summary>A hover over a past stop, from what it holds (<see cref="TakenSnapshot.Read"/>): the value's row, opening into the members
    /// it holds, or, under the name's description, that it holds none. Null for a name that is no value's (a type's, a
    /// keyword's, a method's), as the editor colours it (<paramref name="kind"/>).</summary>
    private async Task<CSharp.DebuggerHover?> PastHover(TakenSnapshot past, DapStackFrame at, string expression, OpenDocument file, int line, TokenKind kind, CancellationToken gone)
    {
        (int, TakenSnapshot?) asked = Showing;
        PastValue read = await ReadPastAsync(past, at, expression);
        return asked != Showing ? null
            : read.Value is not null ? new CSharp.DebuggerHover(expression) { Values = PastRows(past, expression, read, (file.Path, line)), Gone = gone }
            : kind is TokenKind.Text or TokenKind.Identifier or TokenKind.Local or TokenKind.Parameter or TokenKind.Field or TokenKind.Property
                ? new CSharp.DebuggerHover(string.Empty) { Unread = InlineValues.Said(expression, read.Why!), Gone = gone }
            : null;
    }

    /// <summary>An expression read from a past stop's frame (<see cref="TakenSnapshot.Read"/>), the names its method declares from its
    /// file's parse where that is open.</summary>
    public async Task<PastValue> ReadPastAsync(TakenSnapshot past, DapStackFrame at, string expression)
    {
        OpenDocument? file = at.Source?.Path is { } source ? editors.Find(source) : null;
        ParsedText? parsed = file?.Syntax is { } syntax ? await syntax.CurrentAsync() : null;
        return past.Read(at, expression, parsed is null ? null : MethodBounds.NamesIn(parsed, Current(file!.Path, at.Line - 1)));
    }

    /// <summary>A past stop's value as a card's rows, asked of nothing but what it holds, or why it holds none.</summary>
    private VariablesList PastRows(TakenSnapshot past, string expression, PastValue read, (string Path, int Line)? pinTo)
    {
        VariablesTree tree = new() { Load = reference => Task.FromResult(past.Values(reference)), InVisualBasic = view.Tree.InVisualBasic };
        tree.Show([read.Value is { } value ? VariableNode.From(value with { Name = expression, NameWords = null }, 0, captured: true)
            : new VariableNode(expression, read.Why!.English, null, 0, 0, VariableRole.Error) { Captured = true, Failure = read.Why }]);
        VariablesList list = new(tree) { DataWatch = DataWatchAsync };
        OffersOf(list, pinTo);
        return list;
    }

    /// <summary>Has a card's rows offer what Variables' do of any stop: Add to Watches, Inspect, a query's text opened, View
    /// Memory, When Did This Change?, and to be pinned to a line, or unpinned there.</summary>
    private void OffersOf(VariablesList list, (string Path, int Line)? pinTo)
    {
        list.EvaluateRequested += (_, request) => IdeErrors.Observe(Evaluate(request.Expression, request.Watch));
        list.TextOpened += (_, node) => TextOpened?.Invoke(this, node.Value);
        list.Refused += OnRefused;
        list.MemoryRequested += (_, request) => MemoryAsked?.Invoke(this, request);
        list.MemoryWhyNot = view.WhyNoMemory;
        list.ChangeRequested += (_, node) => IdeErrors.Observe(SaidWhenChangedAsync(node.Recorded!));
        list.ChangeWhyNot = WhyNotWhenChanged;
        if (pinTo is { } line)
        {
            list.PinRequested += (_, node) => Breakpoints.Pins.Toggle(line.Path, line.Line, node.Expression!);
            list.Pinned = node => node.Expression is { } pinned && Breakpoints.Pins.At(line.Path, line.Line, pinned) is not null;
        }
    }

    /// <summary>The parameter a .feature file's outline placeholder at an offset is in its scenario's test, named as Reqnroll's
    /// generator names it (its words joined, the first in lower case): a stop in an example shows its value; none elsewhere
    /// in a feature, whose words are no C#.</summary>
    internal static string? PlaceholderAt(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        int start = text.GetLineStart(line);
        string written = text.GetLineText(line);
        int at = offset - start;
        int open = written.LastIndexOf('<', Math.Clamp(at, 0, Math.Max(written.Length - 1, 0)));
        int close = open < 0 ? -1 : written.IndexOf('>', open);
        if (open < 0 || close < at - 1 || close <= open + 1)
        {
            return null;
        }
        string[] words = written[(open + 1)..close].Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words.All(w => w.All(char.IsLetterOrDigit)))
        {
            return null;
        }
        string name = char.ToLowerInvariant(words[0][0]) + words[0][1..] + string.Concat(words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        return char.IsDigit(name[0]) ? null : name;
    }

    /// <summary>Whether a hover at an offset of a file reads text a frame can see: in the frame's own file, inside the method
    /// it stopped in with its lambdas and local functions (<see cref="MethodBounds"/>, or outside C#
    /// <see cref="ReadsOutsideCSharpAsync"/>); anywhere in it where that can't be told (a decompiled frame's; a place in no method).
    /// A frame with no file sees decompiled code alone.</summary>
    private async Task<bool> SeesAsync(DapStackFrame at, OpenDocument file, int offset, string expression)
    {
        if (at.Source?.Path is not { } source)
        {
            return file.IsDecompiled;
        }
        if (!PathNames.Same(source, file.Path))
        {
            return false;
        }
        if (at.DecompiledSourceInfo is not null)
        {
            return true;
        }
        if (file.Syntax is not { } syntax)
        {
            return (await ReadsOutsideCSharpAsync(file, file.Text.Snapshot.GetLineFromOffset(offset), expression, offset))(at);
        }
        TextPosition place = Current(file.Path, at);
        ParsedText parsed = await syntax.CurrentAsync();
        return MethodBounds.At(parsed, place.Line, place.Column) is not { } method || (method.Start <= offset && offset <= method.End);
    }

    /// <summary>Quick Evaluate Expression: the selection, else the expression the hover reads at the caret, evaluated in the
    /// chosen frame of the stop shown as the Evaluate box runs one (a past stop's read from what that holds), its value the
    /// card's row at the expression's start, which opens into its members as a hovered value's does; one that does not evaluate
    /// is a row of what went wrong. The card goes with the stop, and nothing shows once the text changed meanwhile.</summary>
    private async Task QuickEvaluateAsync(ActionContext context)
    {
        UiThread.Check();
        if (Session is not { State: DebugState.Paused } session || frame is not { } at || context.Symbol is not { Length: > 0 } expression)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        (int Stop, TakenSnapshot? Past) asked = Showing;
        CodeEditor editor = context.Editor;
        TextSnapshot text = editor.Document.Snapshot;
        Selection primary = editor.Selections.Primary;
        int start = primary.IsEmpty ? Math.Max(0, ExpressionStart(text, primary.Caret)) : primary.Start;
        CancellationToken gone = stopShown.Token;
        (string, int)? pinTo = context.File is { } file ? (file.Path, context.Caret.Line) : null;
        VariablesList rows;
        if (at is LiveFrame live)
        {
            EvaluateResponse? value = null;
            Words? error = null;
            try
            {
                value = await session.EvaluateAsync(expression, live, QuickContext);
            }
            catch (DapException failed)
            {
                error = failed.Why;
            }
            rows = HoverValues(session, live, asked.Stop, expression, value, QuickContext, error, pinTo);
        }
        else if (asked.Past is { } past)
        {
            rows = PastRows(past, expression, await ReadPastAsync(past, at, expression), pinTo);
        }
        else
        {
            return;
        }
        if (asked != Showing || editor.Document.Snapshot != text)
        {
            return;
        }
        QuickValueRead?.Invoke(this, (start, new CSharp.DebuggerHover(expression) { Values = rows, Gone = gone }));
    }

    /// <summary>How Quick Evaluate Expression asks for its value: as the Evaluate box does, a call run as it is written.</summary>
    private const string QuickContext = EvaluateContexts.Repl;

    /// <summary>Where the expression the hover reads at an offset begins (<see cref="ExpressionAt"/>), or -1 with none.</summary>
    private static int ExpressionStart(TextSnapshot text, int offset)
    {
        if (ExpressionAt(text, offset) is not { } expression)
        {
            return -1;
        }
        int end = Math.Min(offset, text.Length);
        while (end < text.Length && SyntaxFacts.IsIdentifierPartCharacter(text[end]))
        {
            end++;
        }
        return Math.Max(0, end - expression.Length);
    }

    /// <summary>A hovered value's rows: its own, opening into its members as the Variables view's rows do, each asked of the
    /// stop it was read at and of no other; its rows' actions are the Variables view's own (Add to Watches, Inspect, Set
    /// Value, a data breakpoint), and a value set there shows the value read again, as <paramref name="context"/> reads it,
    /// with what was open still open. One that did not evaluate is its <paramref name="error"/>'s row.</summary>
    private VariablesList HoverValues(DebugSession session, LiveFrame at, int stop, string expression, EvaluateResponse? value, [IdentifierOf(typeof(EvaluateContexts))] string context = EvaluateContexts.Hover,
        Words? error = null, (string Path, int Line)? pinTo = null)
    {
        VariablesTree tree = new()
        {
            Load = async reference => stop == shown && session.State == DebugState.Paused
                ? await session.VariablesAsync(reference)
                : throw new DapException(DapCommands.Variables, DebuggingWords.GoneOnFromStop),
            Compared = row => stop == shown && session.State == DebugState.Paused && ChangedSince(session, at, row),
            InVisualBasic = VisualBasicNames.IsFile(at.Source?.Path),
        };
        tree.Show([value is not null ? Hovered(value) : new VariableNode(expression, error?.English ?? string.Empty, null, 0, 0, VariableRole.Error) { Failure = error }]);
        VariablesList list = new(tree) { DataWatch = DataWatchAsync };
        list.DataBreakpointRequested += (_, node) => IdeErrors.Observe(ToggleDataBreakpointAsync(node));
        list.SetValueRequested += (_, request) => IdeErrors.Observe(SetHoveredAsync(request.Node, request.Value));
        list.RunWithThreadsRequested += (_, node) => IdeErrors.Observe(RunWithThreadsAsync(node, tree, at));
        OffersOf(list, pinTo);
        list.MarkRequested += (_, node) => IdeErrors.Observe(MarkAsync(node, at));
        list.MarksWhyNot = () => session.MarksWhyNot;
        return list;

        VariableNode Hovered(EvaluateResponse read) => new(expression, read.Result, read.Type, read.VariablesReference, 0, VariableRole.Value)
        {
            Failure = read.ResultWords?.Said,
            EvaluateName = expression,
            NeedsThreads = VariableNode.SaysNeedsThreads(read.PresentationHint),
            Mark = read.Mark,
            MemoryReference = read.MemoryReference,
        };

        async Task SetHoveredAsync(VariableNode node, string typed)
        {
            if (!await SetValue(node, typed, at) || stop != shown)
            {
                return;
            }
            try
            {
                EvaluateResponse again = await session.EvaluateAsync(expression, at, context);
                if (stop == shown)
                {
                    await list.ShowAgain([Hovered(again)]);
                }
            }
            catch (DapException)
            {
                // The value set shows in Variables; the card keeps what it read.
            }
        }
    }

    /// <summary>The member access chain ending at the word around an offset: "this.name" for "name" in
    /// "this.name.Length".</summary>
    public static string? ExpressionAt(TextSnapshot text, int offset)
    {
        if (offset >= text.Length || !SyntaxFacts.IsIdentifierPartCharacter(text[offset]))
        {
            if (offset == 0 || offset > text.Length || !SyntaxFacts.IsIdentifierPartCharacter(text[offset - 1]))
            {
                return null;
            }
            offset--;
        }
        int end = offset;
        while (end < text.Length && SyntaxFacts.IsIdentifierPartCharacter(text[end]))
        {
            end++;
        }
        int start = offset;
        while (true)
        {
            while (start > 0 && SyntaxFacts.IsIdentifierPartCharacter(text[start - 1]))
            {
                start--;
            }
            if (start > 1 && text[start - 1] == '.' && SyntaxFacts.IsIdentifierPartCharacter(text[start - 2]))
            {
                start--;
                continue;
            }
            break;
        }
        string expression = text.GetText(start, end - start);
        return expression.Length == 0 || !SyntaxFacts.IsIdentifierStartCharacter(expression[0]) || Keywords.Contains(expression) ? null : expression;
    }

    private static readonly HashSet<string> Keywords =
    [
        "var", "int", "long", "string", "bool", "double", "float", "decimal", "char", "byte", "object", "void", "class",
        "struct", "record", "interface", "enum", "namespace", "using", "public", "private", "protected", "internal",
        "static", "readonly", "const", "new", "return", "if", "else", "for", "foreach", "while", "do", "switch", "case",
        "break", "continue", "in", "is", "as", "await", "async", "true", "false", "null", "throw", "try", "catch", "finally",
    ];

    /// <summary>A session started, stopped, ran on or ended: its tab follows, and the window when the tab is chosen. A stop
    /// in a program not chosen chooses its tab; the chosen one's end chooses another still debugged (one paused first).</summary>
    private async Task OnStateChanged(DebugTab tab)
    {
        if (disposed || tab.Session is not { } session || !view.Sessions.Contains(tab))
        {
            return;
        }
        // Heard in the flow of whoever started it, it is theirs who last set it going.
        AgentAsks.Go(session.AgentBeside);
        if (tab.App is { } app)
        {
            app.Held = session.State == DebugState.Paused;
        }
        // What the program wrote before it stopped or ended is shown before the stop or the end is.
        if (session.State == DebugState.Ended)
        {
            tab.Console.Input = null;
            tab.Console.Sink.End(ConsoleStream.Output);
            tab.Console.Sink.End(ConsoleStream.Error);
            tab.Console.Sink.End(ConsoleStream.System);
            StopFollowing(tab);
            tab.HasEnded = true;
            tab.HotReload?.End();
            tab.LetGoOfHooks();
            tab.Lines = null;
        }
        tab.Console.Flush();
        tab.OnStateChanged();
        if (disposed || !view.Sessions.Contains(tab))
        {
            return;
        }
        if (session.State == DebugState.Paused && session.Stops != tab.StopTold)
        {
            tab.StopTold = session.Stops;
            Stopped?.Invoke(this, session);
        }
        // XAML applied while the program was paused, whose UI answers once it runs.
        if (session.State == DebugState.Running && tab.App?.Xaml is { Waiting: true, Changed: true })
        {
            IdeErrors.Observe(ApplyAsync([tab], SettingsRestart, xamlOnly: true));
        }
        // C# applied while either half was paused, which the pages take once both run.
        if (session.State == DebugState.Running)
        {
            IdeErrors.Observe(PagesGoneOnAsync(tab.Companion ?? tab));
        }
        if (tab != chosen)
        {
            if (session.State == DebugState.Paused)
            {
                await ChooseAsync(tab);
                return;
            }
            Message?.Invoke(this, Told(tab));
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        await Show(tab, say: true);
        if (session.State == DebugState.Ended && tab == chosen && Next() is { } next)
        {
            // Said of the end, the status bar keeps it.
            await ChooseAsync(next, say: false);
            return;
        }
        if (session.State == DebugState.Ended && !disposed && !view.Sessions.Any(t => t.IsLive))
        {
            view.ShowWritten();
            AllEnded?.Invoke(this, view.ShownSnapshot is not null || view.Sessions.Any(t => t.Console.Sink.HasWritten));
        }
    }

    /// <summary>The last program debugged ended, its end shown: whether the Debug window has anything of them left to read (what
    /// one wrote, a snapshot shown).</summary>
    public event EventHandler<bool>? AllEnded;

    /// <summary>The chosen tab's session as it now is, in the window: the toolbar for its state, and its stop shown, or the
    /// last one's let go a moment after it runs on, or its end.</summary>
    private async Task Show(DebugTab tab, bool say)
    {
        DebugSession session = tab.Session!;
        if (session.State != DebugState.Paused)
        {
            FollowTimeline(session);
            LeavePastMoment();
        }
        view.SetState(session.State);
        view.ShowDetachable(session.Attached && session.State is DebugState.Running or DebugState.Paused);
        // Every stop is new and every run lets the last one's frames and values go: none is asked of again.
        NextShown();
        view.SayMoved(null);
        frame = null;
        threadShown = null;
        Stop = null;
        // A stop keeps a moment's wait begun as the program went on, so an earlier stop's frames and values never stand as its own.
        if (session.State != DebugState.Paused)
        {
            clearing.Stop();
        }
        else if (!clearing.IsWaiting && (framesListed >= 0 || valuesListed >= 0))
        {
            clearing.Restart();
        }
        showing = session.State == DebugState.Paused ? (System.Diagnostics.Stopwatch.GetTimestamp(), null) : null;
        switch (session.State)
        {
            case DebugState.Paused:
                int stop = shown;
                await ShowStop(session);
                // A recording's stop says how many moments it holds, read beside the frames.
                await WindowReadAsync(session);
                if (stop != shown)
                {
                    break;
                }
                if (say)
                {
                    Message?.Invoke(this, Told(tab));
                }
                break;
            case DebugState.Running:
                editors.CodeEditor.CancelChoices();
                executionPoint = null;
                stopException = null;
                lastResult = null;
                bindingStop = null;
                bindingFrame = null;
                UpdateAllMarks();
                ClearInlineValues();
                IdeErrors.Observe(ShowPinsAsync());
                clearing.Restart();
                if (say)
                {
                    Message?.Invoke(this, Told(tab));
                }
                break;
            case DebugState.Ended:
                executionPoint = null;
                UpdateAllMarks();
                ClearInlineValues();
                IdeErrors.Observe(ShowPinsAsync());
                // A snapshot shown stays: it was taken as the program ran, its session's end no matter.
                if (view.ShownSnapshot is null)
                {
                    ListFrames([], null, [], null);
                    ListValues([]);
                }
                view.SetState(DebugState.Ended);
                if (say)
                {
                    Message?.Invoke(this, Told(tab));
                }
                break;
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A session's state in words, and with several programs debugged how many are and which are paused: the status
    /// bar's as it changes, and <see cref="Summary"/>'s.</summary>
    private Words Told(DebugTab tab)
    {
        Words said = Said(tab);
        List<DebugTab> live = [.. view.Sessions.Where(t => t.IsLive && t.Session is not null)];
        // A Godot game's GDScript tab and its C# one are one program.
        int programs = live.Count(t => t.Companion is not { IsLive: true });
        if (live.Count == 0 || programs <= 1 && live.All(t => t == tab || t.Companion == tab || tab.Companion == t))
        {
            return said;
        }
        string[] paused = [.. live.Where(t => t.Session!.State == DebugState.Paused).Select(t => t.Name)];
        return paused.Length > 0 ? DebuggingWords.ToldPaused(said, programs, Plural.Listed(Words.Names(paused))) : DebuggingWords.Told(said, programs);
    }

    /// <summary>A session's state in words; what its stop was read to be only for the chosen tab, whose stop is read; while it
    /// runs, what of it the debugger cannot debug.</summary>
    private Words Said(DebugTab tab) =>
        tab.Session!.State is DebugState.Starting or DebugState.Running && tab.Plan?.NotDebugged is { } notDebugged
            ? Clauses.Then(Said(tab.Session!, tab.Name, tab == chosen), notDebugged)
            : Said(tab.Session!, tab.Name, tab == chosen);

    /// <summary>Why a program paused, in Passenger's words where the protocol names the reason, else as its adapter wrote it.</summary>
    private static Words StopReasonWords(string? reason) => reason switch
    {
        StopReasons.Step or StopReasons.Breakpoint or StopReasons.Exception or StopReasons.Pause or StopReasons.Entry or StopReasons.Goto => DebuggingWords.StopReason(reason),
        StopReasons.FunctionBreakpoint => DebuggingWords.StopReason("function"),
        StopReasons.DataBreakpoint => DebuggingWords.StopReason("data"),
        StopReasons.InstructionBreakpoint => DebuggingWords.StopReason("instruction"),
        _ => Words.Verbatim(reason ?? string.Empty),
    };

    /// <summary>A session's state in words, at a stop of a recording how many moments it holds.</summary>
    private Words Said(DebugSession session, string name, bool read) =>
        session.State == DebugState.Paused && read && RecordedAtStop(session) is int recorded and > 0
            ? DebuggingWords.PausedRecorded(SaidInPass(session, name, read), recorded)
            : SaidInPass(session, name, read);

    /// <summary>A session's state in words, a stop in a Blazor component with the run of it (<see cref="BlazorPass"/>).</summary>
    private Words SaidInPass(DebugSession session, string name, bool read) =>
        session.State == DebugState.Paused && read && passStop is { } come && come.Stop == shown
            ? DebuggingWords.PausedInPass(SaidStopped(session, name, read), come.Pass) : SaidStopped(session, name, read);

    /// <summary>A session's state in words, as <see cref="Said(DebugSession, string, bool)"/> says it but for what a
    /// recording holds.</summary>
    private Words SaidStopped(DebugSession session, string name, bool read) => session.State switch
    {
        DebugState.Starting when session.Records && session.RecordsNothing is null => DebuggingWords.DebuggingRecorded(name),
        DebugState.Starting => DebuggingWords.DebuggingName(name),
        DebugState.Paused when !read => DebuggingWords.PausedFor(name, StopReasonWords(session.StopReason)),
        DebugState.Paused when stopException is { } thrown => DebuggingWords.PausedOn(name, thrown.Said),
        DebugState.Paused when undescribed is { } why => DebuggingWords.PausedOnUndescribed(name, why),
        DebugState.Paused when session.DataStop is ({ } watched, var change) => change is null
            ? DebuggingWords.DataBreakpointHit(name, watched.Named) : DebuggingWords.DataBreakpointHitChange(name, watched.Named, change),
        DebugState.Paused when session.PropertyStop is { } property => propertyChange is null
            ? DebuggingWords.PropertyBreakpointHit(name, property.Named) : DebuggingWords.PropertyBreakpointHitChange(name, property.Named, propertyChange),
        DebugState.Paused when bindingStop is { } failed => BindingErrors.Where(failed.Problem) is { } where
            ? DebuggingWords.PausedOnBindingErrorAt(name, where, BindingErrors.Stopped(failed.Problem.Failure))
            : DebuggingWords.PausedOnBindingError(name, BindingErrors.Stopped(failed.Problem.Failure)),
        DebugState.Paused when session.BindingErrorStop => DebuggingWords.PausedOnBindingErrorUndescribed(name),
        DebugState.Paused when session.StoppedShortOf is int line => DebuggingWords.PausedShortOf(name, StopReasonWords(session.StopReason), (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        DebugState.Paused when stoppedOn is { } thread => DebuggingWords.PausedForOn(name, StopReasonWords(session.StopReason), thread),
        DebugState.Paused => DebuggingWords.PausedFor(name, StopReasonWords(session.StopReason)),
        DebugState.Running when session.ShuttingDown is { } said => said,
        DebugState.Running when session.Progress is { } busy => DebuggingWords.WaitsForDebugger(name, busy),
        DebugState.Running when session.Records && session.RecordsFromStart && session.RecordsNothing is null => DebuggingWords.RunningRecorded(name),
        DebugState.Running => DebuggingWords.Running(name),
        _ when session.Detached => DebuggingWords.DetachedRunsOn(name),
        _ when session.Gone is { } gone => DebuggingWords.DebuggingEndedWhy(name, gone),
        _ => session.Failure is { } failure ? DebuggingWords.DebuggingEndedWhy(name, failure)
            : session.EndedAsAsked ? DebuggingWords.ProgramStopped(name)
            : session.ExitCode is int code ? DebuggingWords.DebuggingEndedWith(name, ExitCodes.Words(code)) : DebuggingWords.DebuggingEnded(name),
    };

    /// <summary>Shows a stop: its exception described, then its thread's frames and the top one's values. An exception the
    /// debugger cannot describe (a getter of its own that never returns) still shows where the program stopped. Held as
    /// background work until the stop is placed (its frames listed, the editor at its line), so a wait for the IDE to be
    /// quiet never ends with the editor about to go there; its values are read after, unheld, as Continue never waits.</summary>
    private async Task ShowStop(DebugSession session)
    {
        int stop = session.Stops;
        try
        {
            await DescribeStop(session);
        }
        finally
        {
            read = (session, stop);
            StopRead?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task DescribeStop(DebugSession session)
    {
        if (session.StoppedThread is not int thread)
        {
            return;
        }
        // A stop shows in place of a snapshot or a recorded moment shown as a past one.
        if (view.ShownSnapshot is not null)
        {
            LetGoOfPast();
            UpdateAllMarks();
        }
        FollowTimeline(session);
        using IDisposable placing = BackgroundWork.Scope();
        int stop = shown;
        stopException = null;
        undescribed = null;
        propertyChange = null;
        bindingStop = null;
        bindingFrame = null;
        if (session.PropertyStop is not null)
        {
            try
            {
                // The inspector's call says the values and what set the new one, its place at the editor's line.
                if ((await session.StackTraceAsync(thread)).FirstOrDefault() is { } changed
                    && ChangeSaid(await session.EvaluateAsync("said", changed, EvaluateContexts.Watch)) is { } said)
                {
                    propertyChange = AppPlaces.At(said.Said, InTextNow(session, SetAt(await session.EvaluateAsync("setAt", changed, EvaluateContexts.Watch))), CSharp.ServerPlaces.Texts(editors));
                }
            }
            catch (DapException)
            {
                // The stop shows without its words.
            }
            if (stop != shown)
            {
                return;
            }
        }
        if (session.BindingErrorStop)
        {
            try
            {
                bindingStop = await ReadBindingStop(session, thread);
            }
            catch (DapException)
            {
                // The stop shows without its words.
            }
            if (stop != shown)
            {
                return;
            }
            if (bindingStop is { } failed)
            {
                view.Console.Say(BindingErrors.StopLine(failed.Problem, Folder), error: true);
            }
        }
        if (session.StopReason == StopReasons.Exception)
        {
            ExceptionInfoResponse? info = null;
            try
            {
                info = await session.ExceptionInfoAsync(thread);
                IReadOnlyList<LiveFrame> stack = await session.StackTraceAsync(thread);
                LiveFrame? thrown = stack.FirstOrDefault(f => f.Source?.Path is not null);
                stopException = (info, Said(info), Describe(info), thrown?.Id ?? -1);
            }
            catch (DapException error)
            {
                undescribed = error.Why;
            }
            if (stop != shown)
            {
                return;
            }
            if (info is not null && TabOf(session) is { } stopped)
            {
                if (HotReloadRace.Is(info) && stopped.RaceTold != session.Stops)
                {
                    stopped.RaceTold = session.Stops;
                    Words race = DebuggingWords.HotReloadSaid(DebuggingWords.RendererRace(DebuggingWords.RestartLink));
                    stopped.Console.Say(race, error: true);
                    stopped.Console.LinkSaid(race, DebuggingWords.RestartLink, new RestartLink());
                }
                ExceptionRead?.Invoke(this, new ThrownStop(stopped, info));
            }
        }
        try
        {
            await ChooseThread(thread, placing);
            // Shown again as a step was refused, on the thread it was asked on.
            if (session.StoppedAgain && askedOn is int again && again != thread && stop == shown && view.Threads.Any(t => t.Id == again))
            {
                await ChooseThread(again);
            }
        }
        catch (DapException error)
        {
            Message?.Invoke(this, DebuggingWords.StopNotShown(error.Why));
        }
        if (stop == shown && Stop is { } come && await BlazorPass.OfAsync(session, come.Frames) is { } pass && stop == shown)
        {
            passStop = (stop, pass);
            view.ShowPass(come.Top, pass);
        }
    }

    /// <summary>The stop that said which run of its Blazor component it is in, by its number, and the words.</summary>
    private (int Stop, Words Pass)? passStop;

    /// <summary>The failed binding the program stopped at, as the inspector's call the debugger stopped in has it: the failure
    /// it gives as the protocol writes one, placed in its XAML, and the call's parameter, which Variables shows as
    /// <c>$bindingError</c>. Null when the call's frame does not say.</summary>
    private async Task<BindingStop?> ReadBindingStop(DebugSession session, int thread)
    {
        if ((await session.StackTraceAsync(thread)).FirstOrDefault() is not { } call)
        {
            return null;
        }
        EvaluateResponse error = await session.EvaluateAsync("bindingError", call, EvaluateContexts.Watch);
        if (StringValue((await session.EvaluateAsync("bindingError.Said", call, EvaluateContexts.Watch)).Result) is not { } said)
        {
            return null;
        }
        BindingFailure? failure;
        try
        {
            failure = JsonSerializer.Deserialize(said, WireJson.Default.BindingFailure);
        }
        catch (JsonException)
        {
            return null;
        }
        if (failure is null)
        {
            return null;
        }
        failure = failure with { Place = InTextNow(session, failure.Place) };
        BindingErrors.FailureFile? file = failure.Place is { } at ? await BindingErrors.FileAsync(at.File, editors.Documents) : null;
        SourcePlace? element = failure.Place is { } place ? AppPlaces.InEditor(place, _ => file?.Text) : null;
        return new BindingStop(BindingErrors.Problem(failure, file), error.Result, error.Type, error.VariablesReference)
        {
            Xaml = element is null ? null : string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(element.File)}:{element.Line}:{element.Column}"),
        };
    }

    /// <summary>A place a session's app tells of its XAML, as it is in the file's text now.</summary>
    private SourcePlace? InTextNow(DebugSession session, SourcePlace? place) =>
        place is not null && view.Sessions.FirstOrDefault(t => t.Session == session)?.App?.Xaml is { } xaml ? xaml.InTextNow(place) : place;

    /// <summary>The members behind a reference: those of <c>$bindingError</c> with its Xaml, which the app wrote at its XAML
    /// compiler's line, at the editor's (<see cref="BindingStop.Xaml"/>).</summary>
    public async Task<IReadOnlyList<DapVariable>> MembersAsync(DebugSession session, int reference)
    {
        IReadOnlyList<DapVariable> members = await session.VariablesAsync(reference);
        return bindingStop is { Xaml: { } xaml } failed && failed.Reference == reference && session == Session
            ? [.. members.Select(m => m.Name == "Xaml" && m.Value.StartsWith('"') ? m with { Value = SymbolDisplay.FormatLiteral(xaml, quote: true) } : m)]
            : members;
    }

    /// <summary>What a property breakpoint's stop says of the change, as the inspector's call gives it (words as the protocol
    /// writes them); null when it says none.</summary>
    private static InspectorSaid? ChangeSaid(EvaluateResponse evaluated)
    {
        try
        {
            return StringValue(evaluated.Result) is { } said ? JsonSerializer.Deserialize(said, WireJson.Default.InspectorSaid) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Where the style that set a watched property is written, as the inspector's call gives it (a place as the
    /// protocol writes one); null when it names none.</summary>
    private static SourcePlace? SetAt(EvaluateResponse evaluated)
    {
        try
        {
            return StringValue(evaluated.Result) is { } said ? JsonSerializer.Deserialize(said, WireJson.Default.SourcePlace) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A string as the debugger shows one, a C# literal, as it is; null for anything else (an error, null).</summary>
    public static string? StringValue(string shown) =>
        shown.Length > 1 && shown[0] == '"' && SyntaxFactory.ParseExpression(shown) is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal
            ? literal.Token.ValueText
            : null;

    /// <summary>Shows a thread's frames, the top one chosen and gone to, its line the execution point; <paramref name="placed"/> is let go once it has been,
    /// before the frame's values are read.</summary>
    private async Task ChooseThread(int thread, IDisposable? placed = null)
    {
        // A past stop's one thread is as it shows it.
        if (Session is not { State: DebugState.Paused } session || view.ShownSnapshot is not null)
        {
            return;
        }
        int stop = shown;
        // Looked at while the stack is read, which takes longer, so the stop waits for a file only where none of these is its.
        BuiltTexts? texts = TabOf(session)?.Texts;
        List<string> marked = FilesMarked();
        Task<bool> looked = texts?.LookAsync(marked) ?? Task.FromResult(false);
        IdeErrors.Observe(looked);
        IReadOnlyList<DapThread> threads = await session.ThreadsAsync();
        IReadOnlyList<LiveFrame> stack = await session.StackTraceAsync(thread);
        if (stop == shown && texts is not null)
        {
            await LookAtTopAsync(texts, looked, marked, stack);
        }
        if (stop != shown)
        {
            return;
        }
        // Shown is the first frame of the user's code (Just My Code), past the inspector's call and a library's own sources.
        LiveFrame? user = stack.FirstOrDefault(FrameRow.IsOwn);
        bool inspected = thread == session.StoppedThread && (session.PropertyStop is not null || session.BindingErrorStop);
        bool thrown = thread == session.StoppedThread && session.StopReason == StopReasons.Exception;
        LiveFrame? top = inspected ? user ?? stack.FirstOrDefault()
            : (thrown ? user : null) ?? stack.FirstOrDefault(f => f.Source?.Path is not null) ?? stack.FirstOrDefault();
        // A stop in a library's code whose file its Source Link points to is shown at that file once downloaded.
        if (top is not null && await LibraryFrameAsync(session, top, resolve: false) is var local && local != top)
        {
            if (stop != shown)
            {
                return;
            }
            stack = [.. stack.Select(f => f == top ? local : f)];
            (user, top) = (user == top ? local : user, local);
        }
        bool shows = !inspected || top == user;
        // Where the thread chosen goes on from, which a step and Set Next Statement move.
        executionPoint = shows && top?.Source?.Path is { } path ? (path, top.Line - 1) : thread == session.StoppedThread ? executionPoint : null;
        if (thread == session.StoppedThread)
        {
            stoppedOn = threads.Any(t => t.IsMain == true) && threads.FirstOrDefault(t => t.Id == thread) is { IsMain: not true } on ? ThreadNames.Of(on) : null;
            Stop = new DebugStop(thread, session.StopReason, stack, top, stopException?.Text) { Binding = bindingStop?.Problem };
            PlaceThrow();
            view.ShowLivePlace(top);
            bindingFrame = bindingStop is not null && shows ? top?.Id : null;
            StopRead?.Invoke(this, EventArgs.Empty);
        }
        if (view.ShownSnapshot is not null)
        {
            // A past stop came to be shown as this one was read.
            return;
        }
        threadShown = (thread, stack);
        ListFrames(threads, threads.FirstOrDefault(t => t.Id == thread), stack, top);
        if (thread == session.StoppedThread)
        {
            FramesShown();
        }
        UpdateAllMarks();
        // The frame is gone to before its first wait, for its values.
        Task values = top is not null ? ChooseFrame(top, navigate: shows) : Task.CompletedTask;
        if (thread == session.StoppedThread && !shows && bindingStop?.Problem.Problem is { Path: { } xaml } failedAt && await FoundPaths.FileAsync(xaml) is { } found && stop == shown)
        {
            // No code of the app's made the binding fail (a template's, a style's): its XAML is where to look.
            Navigate?.Invoke(this, (found, failedAt.Position));
        }
        placed?.Dispose();
        await values;
        if (texts is not null)
        {
            IdeErrors.Observe(LookOnAsync(texts, stack));
        }
    }

    private async Task ChooseFrame(DapStackFrame chosen, bool navigate, bool resolve = false)
    {
        if (view.ShownSnapshot is { } snapshot)
        {
            ShowSnapshotFrame(snapshot, chosen, navigate);
            await SayStepBackAsync();
            return;
        }
        if (Session is not { State: DebugState.Paused } session || chosen is not LiveFrame live)
        {
            return;
        }
        int stop = shown;
        chosen = await LibraryFrameAsync(session, live, resolve);
        if (stop != shown || Session != session || view.ShownSnapshot is not null)
        {
            return;
        }
        frame = chosen;
        if (navigate && chosen.Source?.Path is { } path)
        {
            await GoToFrameAsync(path, chosen);
            if (stop != shown || Session != session)
            {
                return;
            }
        }
        // Once the editor gone to is laid out, which says what stands in sight.
        UiThread.Post(() =>
        {
            if (stop == shown)
            {
                placedStop = stop;
                IdeErrors.Observe(SayStepBackAsync());
            }
        }, DispatcherPriority.Loaded);
        await ShowVariables();
    }

    /// <summary>Goes to a frame's line where its file is on this disk, asked off the window's thread (the stack's path is
    /// left as the debugger named it where no file was there as it was read, <see cref="FoundPaths.FileAsync"/>), while
    /// it is still the frame chosen.</summary>
    private async Task GoToFrameAsync(string path, DapStackFrame chosen)
    {
        if (await FoundPaths.FileAsync(path) is { } file && frame == chosen)
        {
            TextPosition place = Current(file, chosen);
            wentTo = (shown, chosen, file, place);
            Navigate?.Invoke(this, (file, place));
        }
    }

    /// <summary>How many snapshots the folder's sessions have taken, which numbers each.</summary>
    private int snapshotsTaken;

    /// <summary>A snapshot point's capture in a tab's program, kept as the folder's newest, named by its point where the
    /// session still knew it, else by the place of its top frame.</summary>
    private void KeepSnapshot(DebugTab tab, SnapshotEvent taken, CodeBreakpoint? point)
    {
        UiThread.Check();
        if (disposed)
        {
            return;
        }
        DapStackFrame? top = taken.Frames.Select(f => f.Frame).FirstOrDefault(f => f.Source?.Path is not null);
        Words place = point?.Location is { } location ? Words.Verbatim(location) : top is not null && view.PlaceShown(top) is { } at ? Words.Verbatim(at)
            : DebuggingWords.SnapshotOfBreakpoint(Words.Verbatim(taken.BreakpointId.ToString(CultureInfo.InvariantCulture)));
        view.Keep(new TakenSnapshot(taken, place, tab.Name, ++snapshotsTaken));
        SnapshotTaken?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A snapshot was kept, the newest of <see cref="DebugModel.Snapshots"/>.</summary>
    public event EventHandler? SnapshotTaken;

    /// <summary>Shows a snapshot as a past stop: its thread's frames, the top one with a source chosen and gone to, and its
    /// values, the point's own expressions above them, read as they were; nothing of the program is asked.</summary>
    public void ShowSnapshot(TakenSnapshot snapshot)
    {
        UiThread.Check();
        view.ShowSnapshot(snapshot);
        // What was read at the live stop, or at the past one before, and still shows goes with it.
        LetGoOfCards();
        pastFrame = snapshot.Top;
        UpdateAllMarks();
        if (snapshot.Moment is null)
        {
            LeaveMoment();
        }
        view.ShowTab(console: false);
        view.Tree.Load = reference => Task.FromResult(snapshot.Values(reference));
        DapThread thread = snapshot.Thread;
        DapStackFrame? top = snapshot.Top;
        view.ShowFrames([thread], thread, snapshot.Frames, top, thread.Id);
        if (top is not null)
        {
            ShowSnapshotFrame(snapshot, top, navigate: true);
        }
        else
        {
            frame = null;
            view.Tree.Show([]);
        }
        PastChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A frame of a snapshot shown: its values as they were read, under the point's own expressions for its top
    /// frame, every row marked as a snapshot's; gone to where it has a source on disk.</summary>
    private void ShowSnapshotFrame(TakenSnapshot snapshot, DapStackFrame chosen, bool navigate)
    {
        if (chosen is LiveFrame)
        {
            // Chosen as the past stop came to be shown.
            return;
        }
        frame = chosen;
        if (pastFrame != chosen)
        {
            // The past stop's mark goes with the frame chosen in it, as its values do.
            pastFrame = chosen;
            UpdateAllMarks();
        }
        if (navigate && chosen.Source?.Path is { } path)
        {
            IdeErrors.Observe(GoToFrameAsync(path, chosen));
        }
        List<VariableNode> rows = [];
        if (chosen.Id == snapshot.Frames.FirstOrDefault()?.Id)
        {
            // Each named by its expression, as a watch's row is.
            rows.AddRange(snapshot.Taken.Asked.Select(value => VariableNode.From(value, 0, captured: true)));
        }
        rows.AddRange(snapshot.ShownValues(chosen).Select(v => VariableNode.From(v, 0, captured: true)));
        if (rows.Count == 0)
        {
            Words unread = snapshot.Unread(chosen);
            rows.Add(new VariableNode(DebuggingWords.NotRead.Shown, unread.English, null, 0, 0, VariableRole.Error) { Captured = true, Failure = unread });
        }
        view.Tree.InVisualBasic = VisualBasicNames.IsFile(frame?.Source?.Path);
        view.Tree.Show(rows);
        view.SayMoved(null);
        if (Session is { State: DebugState.Paused })
        {
            // The lines show the past stop's values as a stop's show its own, until the program goes on.
            Dictionary<string, string> values = [];
            foreach (VariableNode row in rows)
            {
                values.TryAdd(row.Name, row.Value);
            }
            ShowInlineValues(chosen, values, returned: chosen.Id == snapshot.Top?.Id ? ReturnedOf(snapshot, rows) : null);
        }
        IdeErrors.Observe(ShowPinsAsync());
    }

    /// <summary>A past stop (a recorded moment, a snapshot) came to be shown, or went for the live one.</summary>
    public event EventHandler? PastChanged;

    /// <summary>No past stop is shown: what still shows of one goes with it.</summary>
    private void LetGoOfPast()
    {
        if (view.ShownSnapshot is null)
        {
            return;
        }
        view.ShowSnapshot(null);
        frame = null;
        threadShown = null;
        LetGoOfCards();
        IdeErrors.Observe(ShowPinsAsync());
        PastChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What a recorded return gave back, as a chip on its line says it ("returned 24.50"): its returned row, the first;
    /// null for another moment, or a return whose value was not read.</summary>
    private static Words? ReturnedOf(TakenSnapshot snapshot, IReadOnlyList<VariableNode> rows) =>
        snapshot.KeptReturned && rows.FirstOrDefault() is { Failure: null } first
            ? DebuggingWords.ReturnedChip(InlineValues.Cut(first.Value))
            : null;

    /// <summary>How often the chosen frame's variables were read, which numbers each reading.</summary>
    private int readings;

    private Task newestReading = Task.CompletedTask;

    /// <summary>Shows the chosen frame's variables, under its watches and the last result evaluated; done once they stand as they now
    /// are: a reading begun meanwhile, as for a watch added or removed, takes the place of this one.</summary>
    private async Task ShowVariables()
    {
        int reading = ++readings;
        newestReading = ListVariablesAsync(reading);
        await newestReading;
        while (reading != readings)
        {
            reading = readings;
            await newestReading;
        }
    }

    /// <summary>Reads and lists them; nothing more is asked once the program has gone on, or a newer reading has begun.</summary>
    private async Task ListVariablesAsync(int reading)
    {
        UiThread.Check();
        if (view.ShownSnapshot is { } snapshot && frame is { } past)
        {
            ShowSnapshotFrame(snapshot, past, navigate: false);
            return;
        }
        if (Session is not { State: DebugState.Paused } session || frame is not LiveFrame current)
        {
            return;
        }
        int stop = shown;
        bool Gone() => stop != shown || reading != readings;
        List<VariableNode> rows = [];
        if (bindingStop is { } failed && Stop is { } stopped && stopped.Frames.Any(f => f.Id == current.Id))
        {
            // The failed binding above the frame's own values, where $exception would be: the inspector call's parameter.
            rows.Add(new VariableNode(BindingStop.Name, failed.Value, failed.Type, failed.Reference, 0, VariableRole.Value) { EvaluateName = BindingStop.Name });
        }
        // Each marked object, read again by its label at every stop, above the watches.
        foreach (string mark in session.Marks.ToList())
        {
            rows.Add(await Evaluated(session, current, mark, VariableRole.Value));
            if (Gone())
            {
                return;
            }
        }
        foreach (string watch in watches.ToList())
        {
            rows.Add(await Evaluated(session, current, watch, VariableRole.Watch));
            if (Gone())
            {
                return;
            }
        }
        if (lastResult is { } result && result.Stop == stop)
        {
            VariableNode row = result.Row;
            rows.Add(new VariableNode(row.Name, row.Value, row.Type, row.Reference, 0, row.Role) { Failure = row.Failure });
        }
        Dictionary<string, string> values = [];
        try
        {
            IReadOnlyList<DapScope> scopes = await session.ScopesAsync(current);
            foreach (DapScope scope in scopes)
            {
                if (Gone())
                {
                    return;
                }
                IReadOnlyList<DapVariable> variables = await session.VariablesAsync(scope.VariablesReference);
                foreach (DapVariable variable in variables)
                {
                    values.TryAdd(variable.Name, variable.Value);
                }
                if (scopes.Count == 1)
                {
                    // One scope (the locals) needs no node of its own.
                    rows.AddRange(variables.Select(v => VariableNode.From(v, 0)));
                }
                else
                {
                    rows.Add(new VariableNode(scope.Name, string.Empty, null, scope.VariablesReference, 0, VariableRole.Scope));
                }
            }
        }
        catch (DapException error)
        {
            rows.Add(new VariableNode(DebuggerWords.ErrorRow.English, error.Reason, null, 0, 0, VariableRole.Error) { Failure = error.Why, NameWords = DebuggerWords.ErrorRow });
        }
        if (frame == current && !Gone())
        {
            ListValues(rows);
            view.SayMoved(null);
            if (aheadShown is { } ahead && ahead.Frame.Id != current.Id)
            {
                aheadShown = null;
            }
            changedShown = new HashSet<string>(rows.Where(row => row.Changed).Select(row => row.Name), StringComparer.Ordinal);
            ShowInlineValues(current, values);
            LocalsShown();
            await ShowPinsAsync();
            await ShowAheadAsync(session, current, stop);
        }
    }

    /// <summary>The stop being shown: when it came, and when its frames were shown, until its locals are.</summary>
    private (long Came, long? Framed)? showing;

    /// <summary>The continue or step the person last asked for, and when, until the stop it comes to is shown.</summary>
    private (string Action, long At)? asked;

    /// <summary>How long the last stop took to show, as passenger.log has it.</summary>
    public StopTimes? LastStopTimes { get; private set; }

    private void FramesShown()
    {
        if (showing is { Framed: null } came)
        {
            showing = came with { Framed = System.Diagnostics.Stopwatch.GetTimestamp() };
        }
    }

    /// <summary>The stop's locals are shown: how long it took, from the step that came to it and from the stop, goes to
    /// passenger.log, since it is what a person waits on at every step.</summary>
    private void LocalsShown()
    {
        if (showing is not { } stop)
        {
            return;
        }
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        showing = null;
        TimeSpan framed = System.Diagnostics.Stopwatch.GetElapsedTime(stop.Came, stop.Framed ?? now);
        TimeSpan listed = System.Diagnostics.Stopwatch.GetElapsedTime(stop.Came, now);
        (string Action, TimeSpan After)? step = asked is { } going ? (going.Action, System.Diagnostics.Stopwatch.GetElapsedTime(going.At, stop.Came)) : null;
        asked = null;
        LastStopTimes = new StopTimes(step?.Action, step?.After, framed, listed);
        IdeErrors.Write($"Debugging {name}: {(step is { } s ? $"{s.Action} stopped {Durations.Said(s.After)} after it was asked, and the stop" : "a stop")} "
            + $"showed its frames {Durations.Said(framed)} and its locals {Durations.Said(listed)} after it came");
    }

    /// <summary>Whether a stop's line says how long the program ran to it (Settings' Show how long the program ran at each
    /// stop, as shown, a preview too): changed at a stop, the stop's lines show it or not at once.</summary>
    public bool ShowsElapsed
    {
        get => showsElapsed;
        set
        {
            if (showsElapsed != value)
            {
                showsElapsed = value;
                ShowInlineValuesAgain();
            }
        }
    }

    private void ShowInlineValuesAgain()
    {
        if (inlineShown is { Frame: LiveFrame } shown && Session is { State: DebugState.Paused })
        {
            ShowInlineValues(shown.Frame, shown.Values);
        }
    }

    private bool showsElapsed = true;

    /// <summary>The frame whose values the lines show and the values, until the program goes on.</summary>
    private (DapStackFrame Frame, IReadOnlyDictionary<string, string> Values)? inlineShown;

    /// <summary>The live frame's values a step changed, by name, which its lines show as changed.</summary>
    private IReadOnlySet<string> changedShown = new HashSet<string>();

    /// <summary>The chip on the live stop's line that says how long the program ran to it, in its file, and what its card says;
    /// null while none is shown.</summary>
    private (string Path, LineAnnotation Chip, Words Said)? ranShown;

    /// <summary>The hover card of the chip that says how long the program ran to the stop: its time whole; false for any
    /// other annotation.</summary>
    internal bool ElapsedCard(OpenDocument document, LineAnnotation chip, CSharp.IHoverCard card)
    {
        if (ranShown is not { } ran || ran.Path != document.Path || ran.Chip != chip)
        {
            return false;
        }
        card.AddText(ran.Said.Capitalized());
        return true;
    }

    /// <summary>The chosen frame's values after the lines of its method, in its file and no other; a past stop's (no
    /// <see cref="LiveFrame"/>) without how long the program ran to the live one, a recorded return's value
    /// (<paramref name="returned"/>) on a chip at its line.</summary>
    private void ShowInlineValues(DapStackFrame current, IReadOnlyDictionary<string, string> values, Words? returned = null)
    {
        bool past = current is not LiveFrame;
        if (disposed)
        {
            return;
        }
        inlineShown = (current, values);
        string? path = current.Source?.Path is { } source ? PathNames.Canonical(source) : null;
        // How long the program ran to its stop, where the stop came to, whichever frame is chosen.
        ranShown = !past && showsElapsed && Stop is { Top: { Source.Path: { } stoppedIn } top } && Session?.Ran is { } time
            ? (PathNames.Canonical(stoppedIn), new LineAnnotation(Current(PathNames.Canonical(stoppedIn), top.Line - 1), DebuggingWords.TimeToStop(Durations.Words(time.Time)), LineAnnotationLook.Chip), Elapsed(time))
            : null;
        ThrownAt? at = null;
        foreach (OpenDocument document in editors.Documents)
        {
            LineAnnotation[] tip = ranShown is { } ran && ran.Path == document.Path ? [ran.Chip] : [];
            if (document.Path != path)
            {
                document.LineAnnotations = tip;
                document.Faded = [];
                continue;
            }
            TextPosition place = Current(document.Path, current);
            int line = place.Line;
            // The code ahead a live stop won't run is faded, the values its locals will take after their lines, the stop's in its own.
            (IReadOnlyList<LineAnnotation> after, IReadOnlyDictionary<string, string> here) = past ? ([], new Dictionary<string, string>()) : ValuesAhead(document, current, line);
            IReadOnlyList<LineAnnotation> inline = document.Syntax is { } syntax ? InlineValues.For(syntax.Current, place, values, past ? null : changedShown, here) : [];
            document.Faded = past ? [] : FadedAhead(document, current);
            inline = [.. inline, .. after];
            // A recorded return's value on its line, before the values its arguments had.
            inline = returned is { } value ? [new LineAnnotation(line, value, LineAnnotationLook.Chip), .. inline] : inline;
            // Its message is the card's under the line, which the line names by its type and how it was thrown.
            if (!past && stopException is { } placed && placed.FrameId == current.Id)
            {
                at = new ThrownAt(placed.Info, document.Path, line);
            }
            // The live stop's exception or failed binding is never a past stop's, whose frames are numbered apart.
            document.LineAnnotations = !past && stopException is { } thrown && thrown.FrameId == current.Id
                ? [new LineAnnotation(line, Thrown(thrown.Info), LineAnnotationLook.ErrorOnGround), .. inline, .. tip]
                : !past && bindingStop is { } failed && bindingFrame == current.Id
                    ? [new LineAnnotation(line, (BindingErrors.Where(failed.Problem) is { } where ? DebuggingWords.BindingErrorAt(where, BindingErrors.Stopped(failed.Problem.Failure))
                        : DebuggingWords.BindingError(BindingErrors.Stopped(failed.Problem.Failure))), LineAnnotationLook.ErrorOnGround), .. inline, .. tip]
                    : [.. inline, .. tip];
        }
        PlaceException(at);
    }

    /// <summary>Says where the live stop's exception is shown, where that changed.</summary>
    private void PlaceException(ThrownAt? at)
    {
        if (at == ExceptionAt)
        {
            return;
        }
        ExceptionAt = at;
        ExceptionShown?.Invoke(this, at);
    }

    /// <summary>How long a program ran to its stop, as the card of its line's chip and an agent's answer say it: the program's own time,
    /// with how long the debugger held it beside where that was longer, else the clock's, each said so.</summary>
    public static Words Elapsed(StopRan ran)
    {
        Words time = Durations.Words(ran.Time);
        if (ran.Held is not { } held)
        {
            return ran.SinceStart ? DebuggingWords.ClockSinceStart(time) : DebuggingWords.ClockSinceStop(time);
        }
        Words own = ran.SinceStart ? DebuggingWords.RanSinceStart(time) : DebuggingWords.RanSinceStop(time);
        return held > ran.Time ? Clauses.Beside(own, DebuggingWords.HeldByDebugger(Durations.Words(held))) : own;
    }

    /// <summary>Each pin's value as last read, whole, or what went wrong reading it, at the stop shown; none while it runs.</summary>
    private readonly Dictionary<PinnedValue, (Words Value, bool Failed)> pinsRead = [];

    /// <summary>How many times the pins were shown, so an earlier showing still reading lets a later one be.</summary>
    private int pinsShown;

    /// <summary>The values pinned to the open files' lines (or <paramref name="only"/>'s), as their editors show them: at a
    /// stop, each read again in the stop's frame of the method it stands in (<see cref="FrameOfAsync"/>), a past stop's from what
    /// it holds, or said to be out of reach where there is none; while the program runs, its expression alone, never a value read
    /// before.</summary>
    private async Task ShowPinsAsync(IReadOnlyList<OpenDocument>? only = null)
    {
        UiThread.Check();
        if (disposed)
        {
            return;
        }
        int showing = only is null ? ++pinsShown : pinsShown;
        (int Stop, TakenSnapshot? Past) asked = Showing;
        DebugSession? paused = Session is { State: DebugState.Paused } stopped && frame is not null ? stopped : null;
        if (only is null)
        {
            pinsRead.Clear();
        }
        foreach (OpenDocument document in only ?? [.. editors.Documents])
        {
            IReadOnlyList<PinnedValue> pins = Breakpoints.Pins.In(document.Path);
            List<LineAnnotation> chips = [];
            foreach (PinnedValue pin in pins)
            {
                if (paused is not null)
                {
                    (Words Value, bool Failed) read = await FrameOfAsync(document, pin) is { } at ? await ReadPinAsync(paused, at, asked.Past, pin.Expression)
                        : (DebuggingWords.PinOutOfReach, false);
                    if (showing != pinsShown || asked != Showing || disposed)
                    {
                        return;
                    }
                    pinsRead[pin] = read;
                }
                chips.Add(new LineAnnotation(pin.Line, PinText(pin), pinsRead.TryGetValue(pin, out (Words, bool Failed) was) && was.Failed ? LineAnnotationLook.ErrorChip : LineAnnotationLook.Chip));
            }
            if (chips.Count > 0 || document.PinnedValues.Count > 0)
            {
                document.PinnedValues = chips;
            }
        }
    }

    /// <summary>An expression pinned, read whole in a frame of the stop shown, or why it could not be: a live stop's evaluated, a
    /// past one's from what it holds.</summary>
    private async Task<(Words Value, bool Failed)> ReadPinAsync(DebugSession session, DapStackFrame at, TakenSnapshot? past, string expression)
    {
        bool inVisualBasic = VisualBasicNames.IsFile(at.Source?.Path);
        if (at is not LiveFrame live)
        {
            PastValue read = past is null ? default : await ReadPastAsync(past, at, expression);
            return read.Value is { } value ? (value.ValueWords?.Said ?? Words.Verbatim(VariableNode.Written(value.Value, value.Type, inVisualBasic)), value.PresentationHint?.Has(DapAttributes.FailedEvaluation) == true)
                : (read.Why ?? DebuggingWords.NotRead, true);
        }
        try
        {
            EvaluateResponse read = await session.EvaluateAsync(expression, live, EvaluateContexts.Watch);
            return (read.ResultWords?.Said ?? Words.Verbatim(VariableNode.Written(read.Result, read.Type, inVisualBasic)), read.PresentationHint?.Has(DapAttributes.FailedEvaluation) == true);
        }
        catch (DapException error)
        {
            return (error.Why, true);
        }
    }

    /// <summary>A pin's chip: its expression, and its value or what went wrong where it was read at the stop shown, as every
    /// value beside the code is said ("total: 10"), a failed read told apart by its chip's colour.</summary>
    private Words PinText(PinnedValue pin) => pinsRead.TryGetValue(pin, out (Words Value, bool Failed) read)
        ? InlineValues.Said(pin.Expression, read.Value)
        : pin.Expression;

    /// <summary>The frame of the stop shown a pin is read in: the one chosen where the pin's line is its method's, else the first of
    /// the chosen thread's whose it is (<see cref="MethodBounds.Reads"/>), so no other method's value of that name is taken for
    /// it. A file that isn't C# is told by its GDScript's parse, else by the lines the debugger says are the frame's method's,
    /// or the statement it stopped at alone where it doesn't say. Null where the stop has none.</summary>
    private async Task<DapStackFrame?> FrameOfAsync(OpenDocument document, PinnedValue pin)
    {
        List<DapStackFrame> frames = [.. (frame is { } first ? view.Frames.Prepend(first) : view.Frames).Where(f => f.Source?.Path is { } file && PathNames.Same(file, document.Path))];
        if (frames.Count == 0)
        {
            return null;
        }
        if (document.Syntax is { } syntax)
        {
            ParsedText parsed = await syntax.CurrentAsync();
            return frames.FirstOrDefault(f => MethodBounds.Reads(parsed, Current(document.Path, f), pin.Line, pin.Expression));
        }
        return frames.FirstOrDefault(await ReadsOutsideCSharpAsync(document, pin.Line, pin.Expression));
    }

    /// <summary>Which frames read what an expression written on a line of a file that isn't C# names there: a GDScript's by its
    /// parse, else those whose method the debugger says the line is, or whose statement it is where it doesn't say. One hovered, at
    /// <paramref name="hovered"/>, is seen in the method's lambdas too, as in C#, and anywhere where the debugger doesn't say.</summary>
    private async Task<Func<DapStackFrame, bool>> ReadsOutsideCSharpAsync(OpenDocument document, int line, string expression, int? hovered = null)
    {
        if (document.Language == Language.GDScript)
        {
            TextSnapshot text = document.Text.Snapshot;
            GDScriptTree tree = await BackgroundWork.Run(() => GDScriptTree.Parse(text.ToString()));
            int Written(int on) => TextNavigation.IndentEnd(text, text.GetLine(Math.Min(on, text.LineCount - 1)));
            return frame => GDScriptScopes.Reads(tree, expression, hovered ?? Written(line), Written(Current(document.Path, frame).Line), frame.Name);
        }
        return frame => frame.MethodLines is not { } lines ? hovered is not null || Holds(frame.Line, frame.EndLine ?? frame.Line)
            : lines.Any(own => (hovered is not null || own.Nested != true) && Holds(own.First, own.Last));

        bool Holds(int first, int last) => Current(document.Path, first - 1) <= line && line <= Current(document.Path, last - 1);
    }

    /// <summary>The hover card of a pin's chip: its expression and its whole value, or what went wrong, then how it is read
    /// and taken away; false for a chip no pin of the file shows.</summary>
    internal bool PinCard(OpenDocument document, LineAnnotation chip, CSharp.IHoverCard card)
    {
        if (chip.Look is not (LineAnnotationLook.Chip or LineAnnotationLook.ErrorChip)
            || Breakpoints.Pins.In(document.Path).FirstOrDefault(p => p.Line == chip.Line && PinText(p).English == chip.Text.English) is not { } pin)
        {
            return false;
        }
        bool read = pinsRead.TryGetValue(pin, out (Words Value, bool Failed) was);
        card.AddCode(read && was.Value.IsVerbatim ? InlineValues.Whole(pin.Expression, was.Value.English) : pin.Expression);
        if (read && !was.Value.IsVerbatim)
        {
            card.AddText(was.Value);
        }
        card.AddText(DebuggingWords.PinCard);
        return true;
    }

    /// <summary>Mark Object on a row: its object marked in the frame its value was read in (the chosen one, else
    /// <paramref name="within"/>'s), or, marked, let go; the frame's values read again, each row of the object showing its
    /// label, and what came of it said.</summary>
    private async Task MarkAsync(VariableNode node, LiveFrame? within)
    {
        if (Session is not { State: DebugState.Paused } session || (within ?? frame as LiveFrame) is not { } at)
        {
            Message?.Invoke(this, ShownPast is null ? Refusals.NothingDebugged : Refusals.SnapshotValue);
            return;
        }
        try
        {
            if (node.Mark is { } mark)
            {
                await session.UnmarkObjectAsync(mark);
                Message?.Invoke(this, DebuggingWords.Unmarked(mark));
            }
            else if (node.Expression is { } expression)
            {
                string label = await session.MarkObjectAsync(expression, at);
                Message?.Invoke(this, DebuggingWords.Marked(expression, label));
            }
        }
        catch (DapException refused)
        {
            Message?.Invoke(this, refused.Why);
            return;
        }
        if (Session == session && session.State == DebugState.Paused)
        {
            await ShowVariables();
        }
    }

    /// <summary>Pin to Line on a row of Variables: its expression pinned to the line the chosen frame stands at, in its file,
    /// or let go where it is pinned there already (Unpin from Line).</summary>
    private void PinRow(VariableNode node)
    {
        if (PinPlace() is not { } place || node.Expression is not { } expression)
        {
            Message?.Invoke(this, Refusals.FrameUnplaced);
            return;
        }
        Breakpoints.Pins.Toggle(place.Path, place.Line, expression);
    }

    /// <summary>Where Pin to Line pins a row of Variables: the line the chosen frame stands at, in its file; null for a frame
    /// of no file.</summary>
    private (string Path, int Line)? PinPlace() => frame?.Source?.Path is { } source
        ? (PathNames.Canonical(source), Current(PathNames.Canonical(source), frame).Line) : null;

    /// <summary>Whether a row read in a frame of the session's stop differs from what its expression read there at the stop
    /// before (<see cref="ChangedValues"/>): a value of the program's own read whole, the debugger's own rows (what a call
    /// returned, the exception stopped at, a marked object's label) passed over.</summary>
    private bool ChangedSince(DebugSession session, LiveFrame at, VariableNode row)
    {
        if (row is not { Expression: { } expression, Failure: null, IsReturnValue: false, IsException: false, Role: VariableRole.Value or VariableRole.Watch }
            || expression.StartsWith('$') || Stop is not { } stop)
        {
            return false;
        }
        for (int place = 0; place < stop.Frames.Count; place++)
        {
            if (stop.Frames[place].Id == at.Id)
            {
                return session.Changes.Changed(session.Stops, ChangedValues.FrameOf(stop.Thread, stop.Frames.Count - place, at.Name), expression, row.Value);
            }
        }
        return false;
    }

    /// <summary>An exception as a stop names it: its type without the namespace, and its message.</summary>
    public static string Describe(ExceptionInfoResponse info) =>
        MessageOf(info) is { Length: > 0 } message ? $"{ShortType(info)}: {message}" : ShortType(info);

    /// <summary>An exception as <see cref="Describe"/> names it, then each inner exception after an arrow, as .NET's text
    /// nests them, its type as C# writes it too: an agent's whole account of it.</summary>
    public static string DescribeWhole(ExceptionInfoResponse info) => Describe(info) + Inner(info.Details?.InnerException);

    private static string Inner(IReadOnlyList<DapExceptionDetails>? inner) => string.Concat((inner ?? []).Select(each =>
        $"\n ---> {TypeNames.Short(each.FullTypeName ?? each.TypeName ?? string.Empty)}{(each.Message is { Length: > 0 } message ? $": {message}" : string.Empty)}{Inner(each.InnerException)}"));

    /// <summary>An exception as its stop says it: <see cref="Thrown"/>, then its message.</summary>
    public static Words Said(ExceptionInfoResponse info) =>
        MessageOf(info) is { Length: > 0 } message ? DebuggingWords.ExceptionSaid(Thrown(info), message) : Thrown(info);

    /// <summary>An exception's type without the namespace and how it was thrown where the debugger says: left unhandled, or
    /// caught and in which method, at <paramref name="caughtAt"/> where that is given (an agent's, path:line).</summary>
    public static Words Thrown(ExceptionInfoResponse info, string? caughtAt = null)
    {
        Words type = Typed(info, ShortType(info));
        return info.CaughtIn is { } caught ? caughtAt is { } place
                ? DebuggingWords.ThrownCaughtAt(type, caught.MethodWords?.Said ?? Words.Verbatim(caught.Method), Words.Verbatim(place))
                : DebuggingWords.ThrownCaught(type, caught.MethodWords?.Said ?? Words.Verbatim(caught.Method))
            : info.BreakMode == DapBreakModes.Unhandled ? DebuggingWords.ThrownUnhandled(type)
            : info.BreakMode == DapBreakModes.UserUnhandled ? DebuggingWords.ThrownUncaughtByCode(type)
            : type;
    }

    /// <summary>An exception's type as a person reads it, a GDScript error's in Passenger's words, else as
    /// <paramref name="named"/>.</summary>
    private static Words Typed(ExceptionInfoResponse info, string named) => info.ExceptionId == Godot.GodotScriptAdapter.ScriptError ? DebuggingWords.GDScriptError : Words.Verbatim(named);

    /// <summary>An exception's type by its full name, as a person reads it.</summary>
    public static Words FullTypeSaid(ExceptionInfoResponse info) => Typed(info, FullType(info));

    /// <summary>An exception's type as C# writes it (<see cref="TypeNames.Short"/>), its full name its tip's and a copy's
    /// (<see cref="FullType"/>).</summary>
    private static string ShortType(ExceptionInfoResponse info) => TypeNames.Short(FullType(info));

    /// <summary>An exception's type by its full name, as the debugger names it.</summary>
    private static string FullType(ExceptionInfoResponse info) =>
        info.Details?.FullTypeName ?? info.Details?.TypeName ?? info.ExceptionId.Replace("CLR/", "", StringComparison.Ordinal);

    private static string? MessageOf(ExceptionInfoResponse info) => info.Details?.Message ?? info.Description;

    private void ClearInlineValues()
    {
        inlineShown = null;
        changedShown = new HashSet<string>();
        aheadShown = null;
        PlaceException(null);
        foreach (OpenDocument document in editors.Documents)
        {
            document.LineAnnotations = [];
            document.Faded = [];
        }
    }

    private static async Task<VariableNode> Evaluated(DebugSession session, LiveFrame frame, string expression, VariableRole role)
    {
        try
        {
            EvaluateResponse value = await session.EvaluateAsync(expression, frame, role == VariableRole.Watch ? EvaluateContexts.Watch : EvaluateContexts.Repl);
            return new VariableNode(expression, value.Result, value.Type, value.VariablesReference, 0, role)
            {
                Failure = value.ResultWords?.Said,
                NeedsThreads = VariableNode.SaysNeedsThreads(value.PresentationHint),
                Mark = value.Mark,
                MemoryReference = value.MemoryReference,
                EvaluateName = role == VariableRole.Watch ? null : expression,
            };
        }
        catch (DapException error)
        {
            return new VariableNode(expression, error.Reason, null, 0, 0, role == VariableRole.Watch ? VariableRole.Watch : VariableRole.Error) { Failure = error.Why };
        }
    }

    /// <summary>Runs a row's expression again with every thread of the program let go, as the person chose on a row whose
    /// evaluation did not end with the others held: what it reads takes the row's place in <paramref name="tree"/> (the
    /// Variables view's, or a hover card's read in <paramref name="within"/>), and what the other threads passed over
    /// meanwhile is said. Nothing else runs an evaluation so.</summary>
    public async Task RunWithThreadsAsync(VariableNode node, VariablesTree tree, LiveFrame? within = null)
    {
        UiThread.Check();
        if (Session is not { State: DebugState.Paused } session || (within ?? frame as LiveFrame) is not { } current)
        {
            Message?.Invoke(this, SharedWords.Refused(VariablesList.RunWithThreads, NotPaused() ?? (ShownPast is null ? Refusals.NotPaused : Refusals.SnapshotValue)));
            return;
        }
        if (node.Expression is not { } expression)
        {
            Message?.Invoke(this, SharedWords.Refused(VariablesList.RunWithThreads, node.NoExpression ?? Refusals.NoExpression));
            return;
        }
        // Held until the row is in, so a picture taken after the choice shows what it read.
        using IDisposable held = BackgroundWork.Scope();
        int stop = shown;
        EvaluateResponse read;
        try
        {
            read = await session.EvaluateAsync(expression, current, node.Role == VariableRole.Watch ? EvaluateContexts.Watch : EvaluateContexts.Repl, letThreadsRun: true);
        }
        catch (DapException error)
        {
            Message?.Invoke(this, DebuggingWords.RunWithThreadsFailed(expression, error.Why));
            return;
        }
        if (stop != shown)
        {
            return;
        }
        tree.Replace(node, VariableNode.RanAgain(node, read));
        if (read.PassedOver is { } passed)
        {
            Message?.Invoke(this, passed.Said);
        }
        await ThreadsRanAsync(session, expression, read);
    }

    /// <summary>Once an evaluation has run with every thread of the chosen session let go (the window's, or an agent's):
    /// Threads and Call Stack as they are now, the shown thread's chosen frame kept where it still is, or else its top one
    /// chosen and its values read; where the frame was kept, Variables says its values were read before every thread ran.</summary>
    public async Task ThreadsRanAsync(DebugSession session, string expression, EvaluateResponse read)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        if (disposed || Session != session || session.State != DebugState.Paused || session.StoppedThread is not int stopped || view.ShownSnapshot is not null)
        {
            return;
        }
        int stop = shown;
        IReadOnlyList<DapThread> threads;
        int thread;
        IReadOnlyList<LiveFrame> stack;
        try
        {
            threads = await session.ThreadsAsync();
            // The shown thread, unless it ended meanwhile.
            thread = view.SelectedThread is { } picked && threads.Any(t => t.Id == picked.Id) ? picked.Id : stopped;
            stack = await session.StackTraceAsync(thread);
        }
        catch (DapException)
        {
            // The program went on or ended first: its next stop is shown whole.
            return;
        }
        if (stop != shown || Session != session || view.ShownSnapshot is not null)
        {
            return;
        }
        threadShown = (thread, stack);
        if (frame is { } current && stack.FirstOrDefault(f => f.Id == current.Id && f.Name == current.Name && f.Line == current.Line && f.Column == current.Column) is { } kept)
        {
            frame = kept;
            ListFrames(threads, threads.FirstOrDefault(t => t.Id == thread), stack, kept);
            view.SayMoved(read.ImplicitOff is null ? DebuggingWords.ValuesMayHaveMoved(expression) : DebuggingWords.ValuesMayHaveMovedImplicitOff(expression));
            return;
        }
        // Its thread moved under an evaluation on another: shown where it is now, its editor left where it was.
        LiveFrame? top = stack.FirstOrDefault(f => f.Source?.Path is not null) ?? stack.FirstOrDefault();
        executionPoint = top?.Source?.Path is { } path ? (path, top.Line - 1) : null;
        UpdateAllMarks();
        ListFrames(threads, threads.FirstOrDefault(t => t.Id == thread), stack, top);
        if (top is not null)
        {
            await ChooseFrame(top, navigate: false);
        }
    }

    /// <summary>What Set Data Breakpoint offers on a row of Variables, the debugger asked: to set one, to remove the one set
    /// on it (Remove Data Breakpoint), or neither and why (the system, the kind of member, the program running).</summary>
    public async Task<DataWatchOffer> DataWatchAsync(VariableNode node)
    {
        UiThread.Check();
        if (node.Captured)
        {
            return new DataWatchOffer(DebuggingWords.SetDataBreakpoint, Refusals.SnapshotValue);
        }
        DebugSession? session = Session;
        (DataBreakpointInfoResponse? info, Words? whyNot) = await DataInfoAsync(node);
        return info?.DataId is { } dataId && session is not null && Breakpoints.FindData(dataId, session) is not null
            ? new DataWatchOffer(DebuggingWords.RemoveDataBreakpoint, null)
            : new DataWatchOffer(DebuggingWords.SetDataBreakpoint, whyNot);
    }

    /// <summary>Sets a data breakpoint on a row of Variables, or removes the one set on it (Set Data Breakpoint, Remove Data
    /// Breakpoint); why it cannot is said in the status bar.</summary>
    public async Task ToggleDataBreakpointAsync(VariableNode node)
    {
        UiThread.Check();
        // Held until the breakpoint is in the store, so a picture taken after the choice shows it.
        using IDisposable held = BackgroundWork.Scope();
        DebugSession? session = Session;
        (DataBreakpointInfoResponse? info, Words? whyNot) = await DataInfoAsync(node);
        if (info?.DataId is not { } dataId || session is null)
        {
            Message?.Invoke(this, DebuggingWords.DataBreakpointNotSet(whyNot ?? Words.Verbatim(string.Empty)));
            return;
        }
        if (Breakpoints.FindData(dataId, session) is { } set)
        {
            Breakpoints.Remove(set);
            return;
        }
        Breakpoints.AddData(dataId, DataLocation(node), session);
    }

    /// <summary>What the debugger says of watching a row: its answer, or why it was not asked or could not answer.</summary>
    private async Task<(DataBreakpointInfoResponse? Info, Words? WhyNot)> DataInfoAsync(VariableNode node)
    {
        if (Session is not { State: DebugState.Paused } session)
        {
            return (null, NotPaused() ?? Refusals.NotPaused);
        }
        if (node.Captured)
        {
            return (null, Refusals.SnapshotValue);
        }
        if (session.DataBreakpointsUnavailable is { } unavailable)
        {
            return (null, unavailable);
        }
        // The value the row is a member of, by the reference its members were listed by; a frame's own rows have none.
        if (node.Parent is not { Reference: > 0, Role: not VariableRole.Scope } owner)
        {
            return (null, Refusals.DataBreakpointNotAMember);
        }
        try
        {
            DataBreakpointInfoResponse info = await session.DataBreakpointInfoAsync(owner.Reference, node.Name);
            return (info, info.DataId is null ? info.DescriptionWords?.Said ?? info.Description : null);
        }
        catch (DapException error)
        {
            return (null, error.Why);
        }
    }

    /// <summary>A watched member as a data breakpoint's stop names it: the member on its object, and its type.</summary>
    private static Words DataLocation(VariableNode node)
    {
        VariableNode owner = node.Parent is { Name: DapRows.RawView, Parent: { } viewed } ? viewed : node.Parent!;
        Words what = Words.Verbatim(owner.Expression ?? owner.Name);
        return owner.Type is { Length: > 0 } type ? DebuggingWords.DataLocationTyped(Words.Verbatim(node.Name), what, Words.Verbatim(TypeNames.Short(type)))
            : DebuggingWords.DataLocation(Words.Verbatim(node.Name), what);
    }

    /// <summary>Says in the status bar, once each, why the debugger refused a data breakpoint (a fifth one, say).</summary>
    private void TellRefusedData()
    {
        refusalsTold.IntersectWith(Breakpoints.Data);
        foreach (DataBreakpoint refused in Breakpoints.Data.Where(d => d is { Status: BreakpointStatus.Invalid, Message: not null }))
        {
            if (refusalsTold.Add(refused))
            {
                Message?.Invoke(this, DebuggingWords.DataBreakpointRefused(refused.Named, refused.Message ?? Words.Verbatim(string.Empty)));
            }
        }
    }

    /// <summary>Shows the chosen frame's variables and inline values again, as a value changed.</summary>
    public Task RefreshAsync() => ShowVariables();

    /// <summary>Set Value: what a row's expression names takes the value typed (a C# expression), in the chosen frame or the
    /// one given (a hover's), and the frame's variables and inline values show what it now is; a refusal is said in the
    /// status bar. True when the value was set.</summary>
    public async Task<bool> SetValue(VariableNode node, string value, LiveFrame? within = null)
    {
        UiThread.Check();
        node.IsEditing = false;
        if (Session is not { State: DebugState.Paused } session || (within ?? frame as LiveFrame) is not { } current || node.Settable is not { } expression)
        {
            return false;
        }
        bool set = true;
        try
        {
            await session.SetExpressionAsync(expression, value, current);
        }
        catch (DapException error)
        {
            Message?.Invoke(this, DebuggingWords.CouldNotSet(expression, error.Why));
            set = false;
        }
        await ShowVariables();
        return set;
    }

    /// <summary>A new stop shown, or none: what the last one's requests bring back is dropped, and what still shows of it goes.</summary>
    private void NextShown()
    {
        shown++;
        view.SayQuiet(null);
        view.SayStepBack(null);
        LetGoOfCards();
    }

    /// <summary>What was read at what is shown and still shows (a hover card's value) goes with it.</summary>
    private void LetGoOfCards()
    {
        CancellationTokenSource gone = stopShown;
        stopShown = new CancellationTokenSource();
        gone.Cancel();
    }

    /// <summary>The live stop's frames listed in the window, as of the stop shown now; none, as of no stop.</summary>
    private void ListFrames(IReadOnlyList<DapThread> threads, DapThread? thread, IReadOnlyList<DapStackFrame> stack, DapStackFrame? top)
    {
        view.ShowFrames(threads, thread, stack, top, Session?.StoppedThread);
        framesListed = stack.Count == 0 ? -1 : shown;
    }

    /// <summary>The live stop's values listed in the window, as of the stop shown now; none, as of no stop.</summary>
    private void ListValues(IReadOnlyList<VariableNode> rows)
    {
        view.Tree.InVisualBasic = VisualBasicNames.IsFile(frame?.Source?.Path);
        // The live program's again, where a past stop's rows opened into what that holds.
        view.Tree.Load = Session is { } session ? reference => MembersAsync(session, reference) : null;
        view.Tree.Show(rows);
        valuesListed = rows.Count == 0 ? -1 : shown;
    }

    /// <summary>Evaluate's Enter, or Add to Watches: a watch is evaluated at every stop, an expression only now, once, its
    /// side effects with it, its result kept for this stop alone.</summary>
    private async Task Evaluate(string expression, bool watch)
    {
        if (watch)
        {
            if (!watches.Contains(expression))
            {
                watches.Add(expression);
            }
        }
        else if (view.ShownSnapshot is not null)
        {
            Message?.Invoke(this, Refusals.SnapshotValue);
            return;
        }
        else if (Session is { State: DebugState.Paused } session && frame is LiveFrame current)
        {
            int stop = shown;
            VariableNode row = await Evaluated(session, current, expression, VariableRole.Result);
            if (stop != shown)
            {
                return;
            }
            lastResult = (stop, row);
        }
        await ShowVariables();
    }

    private void UpdateAllMarks()
    {
        foreach (OpenDocument document in editors.Documents)
        {
            UpdateMarks(document);
        }
    }

    private void UpdateMarks(string path)
    {
        foreach (OpenDocument document in editors.Documents.Where(d => d.Path == path))
        {
            UpdateMarks(document);
        }
    }

    private void UpdateMarks(OpenDocument document)
    {
        if (disposed)
        {
            return;
        }
        SayDiffers(document);
        bool debugging = IsDebugging;
        bool muted = Breakpoints.Muted;
        TextSnapshot text = document.Text.Snapshot;
        ParsedText? parsed = Breakpoints.In(document.Path).Any(b => b.Column is not null) && document.Syntax?.Current is { } current
            && ReferenceEquals(current.Text, text) ? current : null;
        List<LineMark> marks = [.. Breakpoints.In(document.Path).Select(b => BreakpointStates.MarkOf(b, debugging, muted,
            // An attribute's or a lambda's breakpoint tints the attribute or the lambda; nothing once it is edited away.
            b.Attribute is { } attribute ? XamlBreakpoints.AttributeRange(text, b.Line, attribute, b.AttributeColumn) ?? new TextRange(0, 0)
                : b.Column is int column ? (parsed is not null && LambdaBreakpoints.Of(parsed, b.Line, column) is { } lambda ? LambdaBreakpoints.Tinted(text, lambda) : new TextRange(0, 0))
                : null)),
            .. Breakpoints.MethodsIn(document.Path).Where(m => m.Line < text.LineCount).Select(m => BreakpointStates.MarkOf(m, debugging, muted))];
        if (executionPoint is { } point && point.Path == document.Path)
        {
            marks.Add(new LineMark(Current(point.Path, point.Line), LineMarkKind.ExecutionPoint));
        }
        // A past stop's place stands apart from the live stop's, which goes on from where it is: its frame chosen's line.
        if (view.ShownSnapshot is { } shownPast && (pastFrame ?? shownPast.Top) is { Source.Path: { } pastIn } past && PathNames.Same(pastIn, document.Path))
        {
            marks.Add(new LineMark(Current(document.Path, Math.Max(0, past.Line - 1)), LineMarkKind.PastPoint));
        }
        document.LineMarks = marks;
    }

    /// <summary>Carries the stop shown in a file through an edit to it: the arrow and the frames' rows from the built lines.
    /// The values go with their lines by themselves (<see cref="OpenDocument.LineAnnotations"/>).</summary>
    private void FollowStop(OpenDocument document, DocumentChangedEventArgs change)
    {
        if (executionPoint is { } point && point.Path == document.Path)
        {
            UpdateMarks(document);
        }
        if (change.After.LineCount != change.Before.LineCount && view.Frames.Count > 0)
        {
            view.ShowPlacesAgain();
        }
    }

    /// <summary>The built place (line and column from zero, as the compiler counted them) a place in a file now has: through
    /// the edits since the build while a session runs, else in the file's text as it is.</summary>
    public TextPosition BuiltPlace(string path, int line, int column)
    {
        if (lines is not null)
        {
            return lines.ToBuilt(path, line, column);
        }
        Lsp.LspPosition at = CSharp.ServerPlaces.CompiledPositionOf(path, CSharp.ServerPlaces.TextOf(editors, path), new TextPosition(line, column));
        return new TextPosition(at.Line, at.Character);
    }

    /// <summary>Whether a line (from zero) of a file is the build's, rather than written since the session began.</summary>
    public bool IsBuiltLine(string path, int line) => lines?.IsBuilt(path, line) ?? true;

    /// <summary>Where a stack frame is in its file now, line and column from zero as the editor counts them (the debugger's are
    /// the compiler's, from one, in the build); null for a frame without a file.</summary>
    public TextPosition? PlaceOf(DapStackFrame frame) => frame.Source?.Path is { } path ? Current(PathNames.Canonical(path), frame) : null;

    /// <summary>Where a frame of a session's program (the chosen one's or another's) is in its file now, through that
    /// session's built lines.</summary>
    public TextPosition? PlaceOf(DapStackFrame frame, DebugSession session)
    {
        if (frame.Source?.Path is not { } path)
        {
            return null;
        }
        int line = Math.Max(0, frame.Line - 1);
        int column = Math.Max(0, frame.Column - 1);
        return TabOf(session)?.Lines?.ToCurrent(PathNames.Canonical(path), line, column) ?? new TextPosition(line, column);
    }

    /// <summary>Where a built line (from one) of a session's program's file is now (from one), through that session's built
    /// lines: a place the debugger names by line alone (a catch, a value ahead, code that won't run).</summary>
    public int LineNow(DebugSession session, string path, int line) =>
        (TabOf(session)?.Lines?.ToCurrent(PathNames.Canonical(path), Math.Max(0, line - 1)) ?? Math.Max(0, line - 1)) + 1;

    /// <summary>Where a built line of a file is now, while a session runs.</summary>
    private int Current(string path, int line) => lines?.ToCurrent(path, line) ?? line;

    /// <summary>Where a frame's built line and column in a file are now, while a session runs.</summary>
    private TextPosition Current(string path, DapStackFrame frame)
    {
        int line = Math.Max(0, frame.Line - 1);
        int column = Math.Max(0, frame.Column - 1);
        return lines?.ToCurrent(path, line, column) ?? new TextPosition(line, column);
    }

    /// <summary>The built line a line of a file has, while a session runs.</summary>
    private int Built(string path, int line) => lines?.ToBuilt(path, line) ?? line;
}

/// <summary>The exact native tab and process started or attached by an additional launch.</summary>
public sealed record DebugLaunch(DebugTab Tab, int ProcessId);

/// <summary>What Set Data Breakpoint offers on a row of Variables: its title (Set Data Breakpoint, or Remove Data
/// Breakpoint on a member watched), and why it cannot be chosen when it cannot.</summary>
public sealed record DataWatchOffer(Words Title, Words? WhyNot);

/// <summary>An exception a tab's program stopped at, as the debugger describes it.</summary>
public sealed record ThrownStop(DebugTab Tab, ExceptionInfoResponse Exception);

/// <summary>The live stop's exception as the editor shows it: under the line (from zero) of the file it was thrown in.</summary>
public sealed record ThrownAt(ExceptionInfoResponse Exception, string Path, int Line);

/// <summary>How long a stop took to show: from the continue or step that came to it (as the status bar names it), when the
/// person asked for one, and from the stop to its frames and to its locals shown.</summary>
public sealed record StopTimes(string? Asked, TimeSpan? ToStop, TimeSpan Frames, TimeSpan Locals);

/// <summary>A stop as the debugger read it: the thread that stopped and why, its frames (the top one with source among
/// them), and the exception it stopped on, described as the stop's line shows it.</summary>
public sealed record DebugStop(int Thread, string? Reason, IReadOnlyList<LiveFrame> Frames, LiveFrame? Top, string? Exception)
{
    /// <summary>The failed binding XAML Binding Errors stopped at, placed in its XAML.</summary>
    public BindingProblem? Binding { get; init; }
}

/// <summary>A failed binding the program stopped at: the failure placed in its XAML (at the member its path misspells, else
/// its control's element), and the inspector call's parameter as the debugger shows it, which opens into its parts.</summary>
public sealed record BindingStop(BindingProblem Problem, string Value, string? Type, int Reference)
{
    /// <summary>Its control's element as the parameter's Xaml names it ("MainWindow.axaml:8:20"), at the editor's line and
    /// column: the app wrote its XAML compiler's, which a lone '\r' above puts lines ahead.</summary>
    public string? Xaml { get; init; }

    /// <summary>Its row in Variables, named as the exception stopped at is <c>$exception</c>; the breakpoint's condition and
    /// log message read it by the same name.</summary>
    public const string Name = "$bindingError";
}

/// <summary>A run Detach acts on: whether it takes Detach where it runs, given the session chosen (null for none), why it
/// cannot now, and the letting go, null once done.</summary>
public sealed record RunDetaching(Func<ActionContext, DebugSession?, bool> Takes, Func<ActionContext, DebugSession?, Words?> WhyNot,
    Func<ActionContext, DebugSession?, Task<Words?>> Detach);
