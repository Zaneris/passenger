using System.Globalization;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>Step back debugging: each program debugged records the calls of its own code from its start, unless Settings
/// turns it off; at a stop, the steps back and forward go through the moments recorded on the stopped thread,
/// over a call's inside, into it, or out of the call holding a moment (<see cref="MomentSteps"/>), each shown as a past stop
/// as a snapshot is, the live stop one step past the newest; the program's own steps go forward through them meanwhile.</summary>
public sealed partial class DebugController
{
    /// <summary>Whether the programs debugged record their calls: the setting's (<see cref="AppSettings.RecordCalls"/>).</summary>
    public bool RecordsCalls
    {
        get => recordsCalls;
        init
        {
            recordsCalls = value;
            view.ShowRecording(value);
        }
    }

    private bool recordsCalls;

    /// <summary>The calls a second each method records at most, the setting's (0 for no limit): each program debugged is told
    /// as it changes.</summary>
    public int CallsASecond
    {
        get;
        set
        {
            UiThread.Check();
            if (field == value)
            {
                return;
            }
            field = value;
            foreach (DebugTab tab in view.Sessions)
            {
                if (tab.Session is { Engine: DebugEngine.Managed, State: not DebugState.Ended } session)
                {
                    Send(session.RecordAsync(session.Records, value));
                }
            }
        }
    } = AppSettings.DefaultRecordedCallsASecond;

    /// <summary>Whether the programs a start under way starts record whatever the setting says: Restart to Record's, on, an
    /// agent's start told not to record, off; null for the setting's.</summary>
    private bool? startsRecording;

    /// <summary>Whether a program starting now records: the setting's, unless a start under way says otherwise.</summary>
    private bool RecordsStarts => startsRecording ?? RecordsCalls;

    /// <summary>Runs <paramref name="start"/>, every program it starts recording or not as <paramref name="on"/> says, the
    /// setting left as it is; a program another start makes meanwhile in this window follows it too.</summary>
    public async Task<T> StartingAsync<T>(bool on, Func<Task<T>> start)
    {
        UiThread.Check();
        bool? was = startsRecording;
        startsRecording = on;
        try
        {
            return await start();
        }
        finally
        {
            startsRecording = was;
        }
    }

    /// <summary>The stopped thread's timeline as last read, for the session and stop it was read at.</summary>
    private (DebugSession Session, int Stop, TimelineResponse Timeline)? timeline;

    /// <summary>The recorded moment shown as a past stop, by its number; null while the live stop or a snapshot is shown.</summary>
    public DapMoment? MomentShown { get; private set; }

    /// <summary>The past stop the frames and values show: a snapshot or a recorded moment; null for none.</summary>
    public TakenSnapshot? ShownPast => view.ShownSnapshot;

    /// <summary>What a session's timeline keeps, let go and left out, as the Timeline pane says it, after whether the program
    /// records now, for an agent; why it records nothing where it does (<see cref="DebugSession.RecordsNothing"/>).</summary>
    public static string TimelineWords(DebugSession session, TimelineResponse read) => session.RecordsNothing is { } why ? why.English
        : $"{(read.Recording ? "Recording" : "Not recording now")}: {DebugModel.Said(read).English}";

    /// <summary>Turns recording on or off for every program debugged now and those started after, as the setting changes.</summary>
    public void SetRecording(bool on)
    {
        UiThread.Check();
        if (recordsCalls == on)
        {
            return;
        }
        recordsCalls = on;
        view.ShowRecording(on);
        foreach (DebugTab tab in view.Sessions)
        {
            if (tab.Session is { Engine: DebugEngine.Managed, State: not DebugState.Ended } session)
            {
                Send(session.RecordAsync(on, CallsASecond));
            }
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Why Restart to Record goes nowhere: nothing debugged, a program that cannot record (another debugger's, one
    /// attached to as it ran or elsewhere), one recording already (every run started while Settings records), or one only
    /// what started it starts again (a test run's host, a game Godot's editor plays); null where restarting it records.</summary>
    public Words? WhyNotRestartToRecord() => NotLive() ?? Session!.RecordsNothing ?? (Session.RecordsFromStart ? Refusals.RecordsAlready
        : TabOf(Session) is { StartedElsewhere: true } ? Refusals.RecordsFromItsStart : null);

    /// <summary>The recorder made ready for a program another program starts held for the debugger to attach to, where it
    /// records (<see cref="RecordsStarts"/>): its region, which the attach takes (<see cref="DebugSession.AttachAsync"/>), and
    /// the variables that load it, which the starter adds to the program's environment; null where nothing records: recording
    /// off, no recorder carried, a profiler of the program's own named, or no region made. A Functions app's worker is never
    /// asked for one (<see cref="DebugSession.FunctionsWorker"/>).</summary>
    public (RecorderRegion Region, IReadOnlyDictionary<string, string> Variables)? RecorderFor(IReadOnlyDictionary<string, string> environment)
    {
        if (!RecordsStarts || CarriedFiles.Recorder is not { } library || RecorderRegion.ProfilerNamedStarting(environment))
        {
            return null;
        }
        // The recorder opens it by its name, then the debugger as it attaches.
        if (RecorderRegion.Make(openers: 2, readsSize: RecorderLayout.DefaultReadsSize) is not { } region)
        {
            return null;
        }
        region.Set(RecorderLayout.States.Recording, true);
        region.Write32(RecorderLayout.Header.Limit, (uint)Math.Max(0, CallsASecond));
        return (region, region.Variables(library));
    }

    /// <summary>Says why a step back or forward went nowhere.</summary>
    private async Task SaidAsync(Task<Words?> stepping)
    {
        if (await stepping is { } why)
        {
            Message?.Invoke(this, why);
        }
    }

    /// <summary>A session as it begins records where its start does (<see cref="RecordsStarts"/>), else keeps why it does not:
    /// Settings' recording off, or its start's asking for none.</summary>
    private void RecordFromStart(DebugSession session)
    {
        if (RecordsStarts && session.Engine == DebugEngine.Managed)
        {
            Send(session.RecordAsync(true, CallsASecond));
        }
        else if (startsRecording == false)
        {
            session.StartedUnrecorded = Refusals.StartedUnrecordedAsked;
        }
    }

    /// <summary>The stopped thread's timeline, read whole once a stop, for the steps through it; refused where the session's
    /// debugger records no calls. The Timeline pane reads only what it shows (<see cref="ReadWindowAsync"/>).</summary>
    public async Task<TimelineResponse> TimelineAsync(DebugSession session)
    {
        UiThread.Check();
        if (session.Engine != DebugEngine.Managed)
        {
            throw new RefusedException(Refusals.RecordsDotnet);
        }
        if (timeline is { } read && read.Session == session && read.Stop == session.Stops)
        {
            return read.Timeline;
        }
        int stop = session.Stops;
        TimelineResponse now = await ReadAsync(session, null);
        timeline = (session, stop, now);
        return now;
    }

    /// <summary>The Timeline pane's read at the stop shown: the session and stop it is of, and the read, which lands as the
    /// stop is said.</summary>
    private (DebugSession Session, int Stop, Task<TimelineResponse?> Read)? windowAtStop;

    /// <summary>What the stopped thread's recording holds, its moments counted rather than listed: the timeline read at this
    /// stop, or the Timeline pane's window of it, which count them all, else a window of none.</summary>
    public async Task<TimelineResponse> TimelineCountAsync(DebugSession session)
    {
        UiThread.Check();
        if (session.Engine != DebugEngine.Managed)
        {
            throw new RefusedException(Refusals.RecordsDotnet);
        }
        if (timeline is { } whole && whole.Session == session && whole.Stop == session.Stops)
        {
            return whole.Timeline;
        }
        if (windowAtStop is { } window && window.Session == session && window.Stop == session.Stops && await window.Read is { } read)
        {
            return read;
        }
        return await ReadAsync(session, new TimelineArguments(Count: 0));
    }

    /// <summary>The stopped thread's timeline, all of it or <paramref name="window"/>, what the debugger says of the recording
    /// taken by the session (<see cref="DebugSession.HeardRecording"/>).</summary>
    private static async Task<TimelineResponse> ReadAsync(DebugSession session, TimelineArguments? window)
    {
        TimelineResponse read = await session.TimelineAsync(session.StoppedThread, window);
        session.HeardRecording(read);
        return read;
    }

    /// <summary>The Timeline pane follows the chosen session: at a stop of a program that records or recorded, its newest
    /// moments read (kept while the stop stays, a moment shown or not), and none while the program runs, has ended or
    /// is another debugger's.</summary>
    private void FollowTimeline(DebugSession? session)
    {
        MomentShown = null;
        if (timeline?.Session.State == DebugState.Ended)
        {
            timeline = null;
        }
        view.ShowRecorded(session is { Engine: DebugEngine.Managed, HasRecorded: true });
        if (session is { State: DebugState.Paused, Engine: DebugEngine.Managed, HasRecorded: true }
            && windowAtStop is { } kept && kept.Session == session && kept.Stop == session.Stops)
        {
            view.ShowMoment(null);
            MarkShown();
            return;
        }
        windowAtStop = null;
        newestAtStop = null;
        view.ForgetTimeline();
        Throw = null;
        view.ShowThrow(null);
        if (session is { State: DebugState.Paused, Engine: DebugEngine.Managed, HasRecorded: true })
        {
            Task<TimelineResponse?> read = ReadWindowAsync(session, new TimelineArguments(Count: DebugModel.MomentsRead));
            windowAtStop = (session, session.Stops, read);
            IdeErrors.Observe(read);
            IdeErrors.Observe(NewestReadAsync(session, read));
            FollowCalls(session);
        }
    }

    /// <summary>The newest moments read at the stop shown, which say whether anything was recorded in its frame lately.</summary>
    private (DebugSession Session, int Stop, TimelineResponse Read)? newestAtStop;

    /// <summary>Keeps the newest moments read at a stop, then says what they tell of where Step Back goes.</summary>
    private async Task NewestReadAsync(DebugSession session, Task<TimelineResponse?> reading)
    {
        int stop = session.Stops;
        if (await reading is { } read && session.Stops == stop)
        {
            newestAtStop = (session, stop, read);
            await SayStepBackAsync();
        }
    }

    /// <summary>The stop (as <see cref="shown"/> counts them) whose frame its editor shows, laid out, so what stands in sight
    /// beside it can be asked.</summary>
    private int placedStop = -1;

    /// <summary>What is said over the live stop's values, decided once a stop: null for nothing.</summary>
    private (int Stop, Words? Said)? quiet;

    /// <summary>Says where Step Back goes from what is shown: under its tip, always, and over the live stop's values, while its
    /// own frame is chosen, where that is further than it looks (<see cref="QuietFrame.Surprises"/>). Asked again as each of
    /// what it reads comes: the stop's newest moments, its frame placed in its editor, another frame or moment chosen.</summary>
    private async Task SayStepBackAsync()
    {
        UiThread.Check();
        view.SayStepBack(StepBackGoes());
        int stop = shown;
        if (quiet?.Stop != stop && placedStop == stop && NewestAtStop is { } newest)
        {
            Words? said = await QuietAsync(newest);
            if (stop != shown)
            {
                return;
            }
            quiet = (stop, said);
        }
        view.SayQuiet(quiet is { } decided && decided.Stop == stop && Stop?.Top is { } top && frame?.Id == top.Id ? decided.Said : null);
    }

    /// <summary>The newest moments read at the stop shown; null until they are.</summary>
    private TimelineResponse? NewestAtStop =>
        newestAtStop is { } newest && Session is { State: DebugState.Paused } now && newest.Session == now && newest.Stop == now.Stops ? newest.Read : null;

    /// <summary>What a stop says over its values of where Step Back goes, where nothing of the person's code was recorded in
    /// its frame for long: since the loop it stands in began, or since the frame did, its start out of sight above it. Null at
    /// any other stop, whose Step Back holds no surprise.</summary>
    private async Task<Words?> QuietAsync(TimelineResponse read)
    {
        if (read.TellsLines || read.Stopped is not double stopped || Stop?.Top is not { Source.Path: { } path } top || MomentSteps.Quiet(read.Moments, read.StopDepth, top) is not { } step)
        {
            return null;
        }
        (int First, int Last)? loop = editors.Find(path)?.Syntax is { } syntax ? MethodBounds.LoopAt(await syntax.CurrentAsync(), Current(path, top.Line - 1)) : null;
        bool sinceLoop = loop is { } around && (step.Line is not int line || Current(path, line - 1) is int at && (at < around.First || at > around.Last));
        if (!step.Surprises(stopped, sinceLoop, () => step.Call is { } call && IsInSight(path, Current(path, call.Place.Line - 1))))
        {
            return null;
        }
        Words before = Durations.Words(step.Goes.Before(stopped));
        return step.SinceStart ? DebuggingWords.QuietCall(action: ActionTitles.StepBack, before: before)
            : DebuggingWords.QuietLoop(action: ActionTitles.StepBack, before: before, moment: step.Said.Said.Said);
    }

    /// <summary>Whether the editor the stop is shown in shows a line (from zero, the editor's) of a file, in no fold.</summary>
    private bool IsInSight(string path, int line)
    {
        if (editors.Active is not { } shownFile || !PathNames.Same(shownFile.Path, path))
        {
            return false;
        }
        List<(int First, int Last)> lines = [];
        editors.CodeEditor.AddLinesShown(0, lines);
        return lines.Any(run => run.First <= line && line <= run.Last);
    }

    /// <summary>Where Step Back goes from what is shown and how long before it that was, as its tip says it; null where it goes
    /// nowhere, or while that is not known: read from every moment the run keeps once they are read, else, for the live
    /// stop's own frame, from its newest.</summary>
    private Words? StepBackGoes()
    {
        if (Stop is null || WhyNotStepBack() is not null)
        {
            return null;
        }
        TimelineResponse? newest = NewestAtStop;
        BackStep? back = null;
        double? from = MomentShown?.Ran;
        if ((ReadAtStop ?? (newest is { } window && window.Moments.Count == window.Total ? window : null)) is { } whole)
        {
            MomentSteps steps = StepsOf(whole);
            MomentPlace? standing = StandingIn(whole, steps);
            back = standing is { } place ? steps.Back(place) : null;
            from ??= whole.Stopped;
            if (whole.TellsLines && standing is { } untold && steps.Untold(untold) is not null)
            {
                // A call's lines are read as the first step goes through them.
                return DebuggingWords.StepBackToLine;
            }
        }
        else if (MomentShown is null && newest is not null && Stop.Top is { } top && frame?.Id == top.Id && MomentSteps.Quiet(newest.Moments, newest.StopDepth, top) is { } quietly)
        {
            back = new BackStep(quietly.Goes, quietly.Said, newest.TellsLines ? BackTo.Line : quietly.SinceStart ? BackTo.Start : BackTo.Moment);
            from = newest.Stopped;
        }
        return back is null || from is not double shownAt ? null : back.To switch
        {
            BackTo.Caller => DebuggingWords.StepBackToCaller,
            BackTo.Line => DebuggingWords.StepBackToLine,
            BackTo.Start => DebuggingWords.StepBackToStart(Durations.Words(back.Goes.Before(shownAt))),
            _ => DebuggingWords.StepBackToMoment(moment: back.Said.Said.Said, before: Durations.Words(back.Goes.Before(shownAt))),
        };
    }

    /// <summary>A window of the stopped thread's moments as the pane asks it (all of them for its filter), shown there while
    /// the stop stays, held as the window's work until it is shown or let go; null where the debugger refused it.</summary>
    private async Task<TimelineResponse?> ReadWindowAsync(DebugSession session, TimelineArguments window)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        int stop = session.Stops;
        TimelineResponse read;
        try
        {
            read = window.Count is null ? await TimelineAsync(session) : await ReadAsync(session, window);
        }
        catch (DapException refused)
        {
            Message?.Invoke(this, refused.Why);
            return null;
        }
        recordedAtStop = (session, stop, read.Recorded);
        if (session == Session && session.Stops == stop && session.State == DebugState.Paused)
        {
            view.ShowTimeline(read);
            ShowThrow(session, read);
        }
        return read;
    }

    /// <summary>At a stop on an exception, the moments that led to its throw where the program recorded them, which the
    /// stop's exception offers (<see cref="ThrowMoments.Steps"/>); null at any other stop, or before its moments are read.</summary>
    public ThrowMoments? Throw { get; private set; }

    /// <summary>The exception's offer at a stop on one, from the moments read there, placed at the stop once it is read
    /// (<see cref="PlaceThrow"/>); none from none.</summary>
    private void ShowThrow(DebugSession session, TimelineResponse? read)
    {
        Throw = read is not null && session.StopReason == StopReasons.Exception ? ThrowMoments.In(read.Moments)?.At(Stop?.Top) : null;
        view.ShowThrow(Throw);
    }

    /// <summary>The exception's offer placed at the stop now read, where its moments were read before it.</summary>
    private void PlaceThrow()
    {
        if (Throw is { } thrown)
        {
            Throw = thrown.At(Stop?.Top);
            view.ShowThrow(Throw);
        }
    }

    /// <summary>Why a step back to the throw of the exception stopped on (or to the call it was thrown in) goes nowhere: no
    /// stop on an exception, a program that records nothing, none of its throw recorded once read, or, from the live stop,
    /// the throw's one the stop itself stands at; null where it goes.</summary>
    private Words? WhyNotStepBackToThrow(bool call) => NotPaused() ?? (Session!.StopReason != StopReasons.Exception ? Refusals.NotOnException
        : Session.RecordsNothing ?? (!Session.RecordsFromStart ? Session.StartedUnrecorded
        : ReadAtStop is { } read && MomentSteps.Throw(read.Moments) is null ? Refusals.ThrowUnrecorded
        : call && ReadAtStop is { } whole && MomentSteps.Throw(whole.Moments) is (_, null) ? Refusals.NoCallHolding
        : !call && MomentShown is null && Throw is { AtStop: true } ? Refusals.ThrownAtStop
        : null));

    /// <summary>Shows the moment the exception stopped on was thrown, or the recorded call it was thrown in; refused, says why.</summary>
    public Task<Words?> StepBackToThrowAsync(bool call) => InTurnAsync(async () =>
    {
        UiThread.Check();
        if (WhyNotStepBackToThrow(call) is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        if (MomentSteps.Throw(read.Moments) is not { } found)
        {
            return Refusals.ThrowUnrecorded;
        }
        if (call && found.Call is null)
        {
            return Refusals.NoCallHolding;
        }
        if (!call && MomentShown is null && ThrowMoments.In(read.Moments)?.At(Stop?.Top) is { AtStop: true })
        {
            return Refusals.ThrownAtStop;
        }
        await ShowMomentAsync(session, read.Moments[call ? found.Call!.Value : found.Thrown]);
        return null;
    });

    /// <summary>How many moments a program had recorded, as last read at its stop.</summary>
    private (DebugSession Session, int Stop, int Recorded)? recordedAtStop;

    /// <summary>How many moments the program has recorded, as read at its stop shown; null before a read lands.</summary>
    private int? RecordedAtStop(DebugSession session) =>
        recordedAtStop is { } read && read.Session == session && read.Stop == session.Stops ? read.Recorded : null;

    /// <summary>Waits for the read of the stop's moments, which its words count.</summary>
    private Task WindowReadAsync(DebugSession session) =>
        windowAtStop is { } kept && kept.Session == session && kept.Stop == session.Stops ? kept.Read.Ended() : Task.CompletedTask;

    /// <summary>The step through the recording under way, which the next waits for, so each press goes on from where the
    /// last went.</summary>
    private Task timeStep = Task.CompletedTask;

    /// <summary>The stopped thread's timeline as read at this stop; null until it is read.</summary>
    private TimelineResponse? ReadAtStop => timeline is { } read && Session is { } now && read.Session == now && read.Stop == now.Stops ? read.Timeline : null;

    /// <summary>Why a step back goes nowhere now (a program started recording nothing has recorded nothing; once the
    /// timeline is read, nothing it keeps is one the step goes to), or it would go through another thread's calls than the one
    /// chosen, as the recording it goes through is the stopped thread's, unless that is asked for
    /// (<paramref name="ofStopped"/>); null where it goes.</summary>
    private Words? WhyNotStepBack(bool ofStopped = false) => NotPaused() ?? (Session!.RecordsNothing is { } unrecordable ? unrecordable
        : !Session.RecordsFromStart ? Session.StartedUnrecorded
        : !Session.HasRecorded ? Refusals.NothingRecorded
        : !ofStopped && ThreadChosen is int chosenThread && chosenThread != Session.StoppedThread
            ? Refusals.StepBackOfStoppedThread(view.Threads.FirstOrDefault(t => t.Id == Session.StoppedThread) is { } recorded ? ThreadNames.Listed(recorded, view.Threads) : ThreadWords.Main)
        : ReadAtStop is { Moments.Count: 0 } && RecordsCalls ? null
        : ReadAtStop is { } read ? Nowhere(read, MomentStep.Back)
        : null);

    /// <summary>Why a step forward through the recording goes nowhere now: the live stop is shown; null where it goes.</summary>
    private Words? WhyNotStepForward() => NotPaused() ?? (MomentShown is null ? Refusals.LiveStop : null);

    /// <summary>The steps through a timeline as last read, for the read they are of.</summary>
    private (TimelineResponse Read, MomentSteps Steps)? walked;

    /// <summary>The steps through a timeline read, made once a read.</summary>
    private MomentSteps StepsOf(TimelineResponse read)
    {
        if (walked is not { } known || known.Read != read)
        {
            walked = known = (read, new MomentSteps(read.Moments, read.StopDepth));
        }
        return known.Steps;
    }

    /// <summary>Where the steps stand in a timeline: the moment shown and its frame chosen, or the live stop and the recorded
    /// call running still that its frame chosen is (the stopped one where another thread's is chosen); null for a frame of the
    /// live stop below every recorded call.</summary>
    private MomentPlace? StandingIn(TimelineResponse read, MomentSteps steps)
    {
        if (MomentShown is { } shown)
        {
            int chosen = ShownPast is { } past && frame is { } at ? past.Frames.ToList().FindIndex(f => f.Id == at.Id) : 0;
            return new MomentPlace(IndexOf(read.Moments, shown), Math.Max(0, chosen), chosen <= 0 ? ShownPast?.Line : null);
        }
        IReadOnlyList<DapStackFrame> stack = Stop?.Frames ?? [];
        int live = frame is { } chosenLive ? stack.ToList().FindIndex(f => f.Id == chosenLive.Id) : 0;
        return steps.Running(stack, Math.Max(0, live)) is int running ? new MomentPlace(read.Moments.Count, running) : null;
    }

    /// <summary>Why a step through the recording goes nowhere from what is shown in a timeline; null where it goes.</summary>
    private Words? Nowhere(TimelineResponse read, MomentStep step)
    {
        MomentSteps steps = StepsOf(read);
        return read.Moments.Count == 0 ? Refusals.NothingRecorded
            : StandingIn(read, steps) is not { } from ? Refusals.NoCallHolding
            : steps.Go(from, step) is not null ? null
            : step == MomentStep.Back ? Refusals.EarliestMoment : Refusals.LiveStop;
    }

    /// <summary>Shows where a step through the recording goes from what is shown (from the live stop, back before it): a
    /// recorded moment as a past stop, its step's frame chosen, or the live stop past the newest; refused, says why.
    /// <paramref name="ofStopped"/> steps the thread stopped back though another is chosen, as an agent's steps do.</summary>
    public Task<Words?> StepInTimeAsync(MomentStep step, bool ofStopped = false) => InTurnAsync(() => SteppedInTimeAsync(step, ofStopped));

    /// <summary>A step through the recording in its turn (<see cref="StepInTimeAsync"/>).</summary>
    private async Task<Words?> SteppedInTimeAsync(MomentStep step, bool ofStopped = false)
    {
        UiThread.Check();
        if ((step == MomentStep.Back ? WhyNotStepBack(ofStopped) : WhyNotStepForward()) is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        MomentSteps steps = StepsOf(read);
        if (StandingIn(read, steps) is { } standing && steps.Untold(standing) is int call)
        {
            await TellLinesAsync(session, read, call);
        }
        if (Nowhere(read, step) is { } nowhere)
        {
            return nowhere;
        }
        MomentPlace from = StandingIn(read, steps)!.Value;
        MomentPlace to = steps.Go(from, step)!.Value;
        if (to.At >= read.Moments.Count)
        {
            await BackToLiveAsync();
            return null;
        }
        // Where no call of the person's code came between a method's start and the stop, the start says so.
        Words? note = Unrecorded(steps.Between(from, to)) ?? (steps.StartsTheStop(to) && Stop?.Top is { } top ? DebuggingWords.NothingCalledBeforeStop(view.PlaceOrName(top)) : null);
        await ShowMomentAsync(session, read.Moments[to.At], to.Frame, note, to.Line);
        return null;
    }

    /// <summary>What a step says of the lines it passed over that aren't known, by why; null for none.</summary>
    private static Words? Unrecorded(string? why) => why switch
    {
        null => null,
        DapLineGaps.TooOften => DebuggingWords.LinesTooOften,
        DapLineGaps.LetGo => DebuggingWords.LinesLetGo,
        _ => DebuggingWords.LinesUntold,
    };

    /// <summary>The lines of the recorded call at <paramref name="call"/> read and taken by the steps through its recording: none, and
    /// its steps the calls it made, where the recording can't tell them.</summary>
    private async Task TellLinesAsync(DebugSession session, TimelineResponse read, int call)
    {
        MomentSteps steps = StepsOf(read);
        LinesResponse lines = read.TellsLines ? await session.LinesAsync(read.Moments[call].Index) : new LinesResponse([], [], [], []);
        steps.Take(call, lines);
    }

    /// <summary>Why the recording is not asked when a value changed: nothing of the program is recorded, or a snapshot's values are
    /// shown, which are of no recording.</summary>
    public Words? WhyNotWhenChanged() => NotPaused() ?? (Session!.RecordsNothing is { } unrecordable ? unrecordable
        : !Session.RecordsFromStart ? Session.StartedUnrecorded
        : !Session.HasRecorded ? Refusals.NothingRecorded
        : ShownPast is { Moment: null } ? Refusals.SnapshotValue
        : null);

    /// <summary>When Did This Change?, its answer said where it goes nowhere.</summary>
    public Task SaidWhenChangedAsync(string expression) => SaidAsync(WhenChangedAsync(expression));

    /// <summary>When Did This Change?: goes back to where the value an expression has in the frame shown, at the live stop or a
    /// recorded moment, last changed, saying there what it was and became; else says why it goes nowhere.</summary>
    public Task<Words?> WhenChangedAsync(string expression) => InTurnAsync(async () =>
    {
        UiThread.Check();
        if (WhyNotWhenChanged() is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        (int Stop, TakenSnapshot? Past) asked = Showing;
        WhenChangedArguments? of = asked.Past is { Moment: { } moment } past
            ? new WhenChangedArguments(expression, Moment: moment.Index, MomentFrame: Math.Max(0, past.Frames.ToList().FindIndex(each => each.Id == frame?.Id)), Line: past.Line)
            // The stop's own frame until it is chosen, as the live stop is only now shown again.
            : (frame ?? Stop?.Top) is LiveFrame live ? new WhenChangedArguments(expression, live.Id) : null;
        if (of is null)
        {
            return Refusals.NoExpression;
        }
        WhenChangedResponse found = await session.WhenChangedAsync(of);
        if (asked != Showing || session != Session)
        {
            return null;
        }
        if (found.Moment is null)
        {
            return found.Said.Said;
        }
        await ShowChosenMomentAsync(session, found.Moment, found.Said.Said, found.Line);
        return null;
    });

    /// <summary>A moment chosen in the Timeline (a row, a call, the overview, the plot) or by an agent's number, shown where the
    /// steps stand at it (<see cref="MomentSteps.Placed"/>): a return at the line that called it, as a step over shows it, and
    /// a call of code not the person's (a loop's turn) at that line too, with what is said of it where given.</summary>
    public async Task ShowChosenMomentAsync(DebugSession session, DapMoment moment, Words? note = null, int? line = null)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        if (moment.Kind != DapMomentKinds.Return && moment.Place.PresentationHint != FrameHints.Subtle)
        {
            await ShowMomentAsync(session, moment, note: note, line: line);
            return;
        }
        // A return's call, which the whole timeline pairs it with, says where the line that called it stands.
        momentAsked = moment.Index;
        TimelineResponse read = await TimelineAsync(session);
        int at = IndexOf(read.Moments, moment);
        if (momentAsked == moment.Index)
        {
            await ShowMomentAsync(session, moment, at < read.Moments.Count ? StepsOf(read).Placed(at).Frame : 0, note);
        }
    }

    /// <summary>Where Run to Cursor goes from the recorded moment shown: the next step ahead standing at the caret's line
    /// (<paramref name="line"/> from zero, the editor's), else the live stop where it stands there; null for neither.</summary>
    private MomentPlace? RunsTo(TimelineResponse read, string path, int line)
    {
        MomentSteps steps = StepsOf(read);
        if (StandingIn(read, steps) is not { } from)
        {
            return null;
        }
        if (steps.RunTo(from, (file, at) => Current(file, at - 1) == line && PathNames.Same(file, path)) is { } ahead)
        {
            return ahead;
        }
        return Stop?.Top is { Source.Path: { } stopped } top && Current(stopped, top.Line - 1) == line && PathNames.Same(stopped, path)
            ? new MomentPlace(read.Moments.Count, 0) : null;
    }

    /// <summary>Why Run to Cursor from a recorded moment shown goes nowhere: once the timeline is read, no moment ahead stands
    /// at the caret's line; null where it goes, or before the read.</summary>
    private Words? WhyNotRunToInTime(string path, int line) =>
        ReadAtStop is { TellsLines: false } read && RunsTo(read, path, line) is null ? Refusals.NoMomentAhead((line + 1).ToString(CultureInfo.InvariantCulture)) : null;

    /// <summary>Run to a line (from zero, the editor's) from the recorded moment shown, as Run to Cursor goes, once the steps
    /// before it have shown where they went; refused, says why.</summary>
    public Task<Words?> RunToInTimeAsync(string path, int line) => InTurnAsync(() => RanToInTimeAsync(path, line));

    /// <summary>Run to Cursor from a recorded moment shown, in its turn: the next moment ahead in the recording at the caret's
    /// line, running nothing, or the live stop where it stands there; refused, says why.</summary>
    private async Task<Words?> RanToInTimeAsync(string path, int line)
    {
        UiThread.Check();
        if (WhyNotStepForward() is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        MomentSteps steps = StepsOf(read);
        for (int told = 0; told < MostCallsTold && StandingIn(read, steps) is { } from; told++)
        {
            bool At(string file, int at) => PathNames.Same(file, path) && Current(file, at - 1) == line;
            if (steps.UntoldAhead(from, At, steps.RunTo(from, At)) is not int call)
            {
                break;
            }
            await TellLinesAsync(session, read, call);
        }
        if (RunsTo(read, path, line) is not { } to)
        {
            return Refusals.NoMomentAhead((line + 1).ToString(CultureInfo.InvariantCulture));
        }
        if (to.At >= read.Moments.Count)
        {
            await BackToLiveAsync();
            return null;
        }
        await ShowMomentAsync(session, read.Moments[to.At], to.Frame, line: to.Line);
        return null;
    }

    /// <summary>The most calls Run to Cursor reads the lines of on its way, so it answers soon.</summary>
    private const int MostCallsTold = 100;

    /// <summary>The calls recorded at the line of the recorded moment shown, where it is read.</summary>
    private IReadOnlyList<(MomentPlace Into, DapMoment Call)>? CallsShown(TimelineResponse read) =>
        StandingIn(read, StepsOf(read)) is { } from ? StepsOf(read).CallsAt(from) : null;

    /// <summary>Why Smart Step Into from a recorded moment shown goes nowhere: once read, no call was recorded at its line.</summary>
    private Words? WhyNotSmartStepInTime() => ReadAtStop is { } read && CallsShown(read) is not { Count: > 0 } ? Refusals.NoCallRecordedAtLine : null;

    /// <summary>Smart Step Into from a recorded moment shown, in its turn: the calls recorded at its line, in the order they
    /// ran, offered in its editor as the program's own calls are, one chosen shown at its start; one alone shown at once.</summary>
    private async Task<Words?> SmartStepInTimeAsync()
    {
        UiThread.Check();
        if (WhyNotStepForward() is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        if (CallsShown(read) is not { Count: > 0 } made)
        {
            return Refusals.NoCallRecordedAtLine;
        }
        List<(TextRange Range, MomentPlace Into)> placed = frame is { Source.Path: { } path } shown && editors.Active is { } file && PathNames.Same(file.Path, path)
            && file.Syntax?.Current is { } parsed ? RecordedCallPlaces.On(parsed, Current(path, shown.Line - 1), made) : [];
        if (placed.Count <= 1)
        {
            await ShowMomentAsync(session, read.Moments[(placed.Count == 1 ? placed[0].Into : made[0].Into).At]);
            return null;
        }
        int asked = momentAsked;
        CodeEditor editor = editors.CodeEditor;
        editor.Focus();
        editor.OfferChoices([.. placed.Select(p => p.Range)], chosen =>
        {
            if (chosen is int index && Session == session && session.State == DebugState.Paused && momentAsked == asked)
            {
                IdeErrors.Observe(ShowMomentAsync(session, read.Moments[placed[index].Into.At]));
            }
        });
        Message?.Invoke(this, DebuggingWords.SmartStepIntoChoose(ActionTips.Keys(EditorActions.Indent) ?? EditorActionTitles.Indent,
            ActionTips.Keys(EditorActions.NewLine) ?? EditorActionTitles.NewLine, ActionTips.Keys(EditorActions.Escape) ?? EditorActionTitles.Escape));
        return null;
    }

    /// <summary>A step through the recording once the one before it has shown where it went.</summary>
    private Task<Words?> InTurnAsync(Func<Task<Words?>> step) => InTurnAsync(_ => step());

    /// <summary>A step in its turn, held as the window's work from the press until it has shown where it went, so a picture
    /// or a test taken after it sees that; <paramref name="step"/> is given the hold to let go of where it hands over to the
    /// program's own step, which the stop it comes to says.</summary>
    private async Task<Words?> InTurnAsync(Func<IDisposable, Task<Words?>> step)
    {
        using IDisposable held = BackgroundWork.Scope();
        Task before = timeStep;
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        timeStep = done.Task;
        try
        {
            await before;
            return await step(held);
        }
        finally
        {
            done.SetResult();
        }
    }

    /// <summary>A step from the stop: from a recorded moment shown, through the recording, Step Over as Step Forward, Step
    /// Into into the call made at the line shown, Step Out to the line that called the method shown (the live stop for one
    /// running still); else the program's own.</summary>
    private Task StepAsync(MomentStep step, Func<DebugSession, int?, Task> live, Words verb) => LiveOrPastAsync(() => ResumeAsync(live, verb), () => SteppedInTimeAsync(step));

    /// <summary>An action whose meaning a recorded moment shown changes, its meaning taken once the steps through the recording
    /// asked before it have shown where they went, so a key pressed as one goes on means what it would after it: from the
    /// live stop <paramref name="live"/>, from a recorded moment <paramref name="past"/>, whose refusal it says.</summary>
    private Task LiveOrPastAsync(Func<Task> live, Func<Task<Words?>> past) => SaidAsync(InTurnAsync(async held =>
    {
        if (MomentShown is null)
        {
            // The program runs on from here, which no picture waits for.
            held.Dispose();
            await live();
            return null;
        }
        return await past();
    }));

    /// <summary>Why a step goes nowhere now: from a recorded moment, as a step forward through the recording; else from the stop.</summary>
    private Words? WhyNotStep() => MomentShown is null ? NotSteppable() : WhyNotStepForward();

    /// <summary>Where the program goes on from while a past stop (a recorded moment, a snapshot) is shown, said as it goes:
    /// the live stop.</summary>
    private void SayGoingOnFromLive()
    {
        if (ShownPast is not null && Stop?.Top is { } top)
        {
            Message?.Invoke(this, DebuggingWords.GoingOnFromLiveStop(view.PlaceOrName(top)));
        }
    }

    private static int IndexOf(IReadOnlyList<DapMoment> moments, DapMoment moment)
    {
        for (int i = 0; i < moments.Count; i++)
        {
            if (moments[i].Index == moment.Index)
            {
                return i;
            }
        }
        return moments.Count;
    }

    /// <summary>The moment asked to be shown last, which one read after it no longer is.</summary>
    private int momentAsked;

    /// <summary>How many moments and lines were asked to be shown, by which the last of two of one call is.</summary>
    private int momentsShown;

    /// <summary>A recorded moment shown as a past stop: its frames, its values as they were, its place gone to, the frame at
    /// <paramref name="chosen"/> (0 its own, 1 the one its call was made from) chosen and marked as its place, with what a
    /// step says of it beside its words, a call's at one of its lines where <paramref name="line"/> says which; one asked for after it while it is read is shown in its place.</summary>
    public async Task ShowMomentAsync(DebugSession session, DapMoment moment, int chosen = 0, Words? note = null, int? line = null)
    {
        UiThread.Check();
        // Held until it is shown, so a picture or a test taken after the choice sees it.
        using IDisposable held = BackgroundWork.Scope();
        int asked = ++momentsShown;
        momentAsked = moment.Index;
        SnapshotEvent read = await session.MomentAsync(moment.Index, line);
        if (session != Session || session.State != DebugState.Paused || momentAsked != moment.Index || asked != momentsShown)
        {
            return;
        }
        Words place = view.PlaceOrName(moment.Place);
        TimelineResponse? known = view.TimelineRead ?? (timeline is { } whole && whole.Session == session && whole.Stop == session.Stops ? whole.Timeline : null);
        ShowSnapshot(new TakenSnapshot(read, place, TabOf(session)?.Name ?? session.Program, moment.Index, moment)
        {
            Recorded = known?.Recorded,
            Stopped = known?.Stopped,
            StopThread = session.StoppedThread,
            Chosen = Math.Min(chosen, Math.Max(0, read.Frames.Count - 1)),
            Note = note,
            Line = line,
            Call = ReadAtStop is { } all && IndexOf(all.Moments, moment) is int at && at < all.Moments.Count ? StepsOf(all).CallOf(at) : null,
        });
        MomentShown = moment;
        view.ShowMoment(moment);
        MarkShown();
        await SayStepBackAsync();
    }

    /// <summary>The live stop shown again in place of a recorded moment.</summary>
    public async Task BackToLiveAsync()
    {
        UiThread.Check();
        momentAsked = 0;
        if (Session is { State: DebugState.Paused } session)
        {
            await DescribeStop(session);
        }
    }

    /// <summary>A stop shown live: no recorded moment is.</summary>
    private void LeaveMoment()
    {
        MomentShown = null;
        view.ShowMoment(null);
    }

    /// <summary>A recorded moment shown as a past stop goes with the stop it led to, once the program runs on or ends: the
    /// frames, values and mark it showed with it. A snapshot shown stays.</summary>
    private void LeavePastMoment()
    {
        if (view.ShownSnapshot is { Moment: not null })
        {
            LetGoOfPast();
            LeaveMoment();
            UpdateAllMarks();
        }
    }
}
