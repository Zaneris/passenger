using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>Step back debugging: while Record Calls is on, each program debugged records the calls of its own code, from its
/// start or from then on; at a stop, the steps back and forward go through the moments recorded on the stopped thread,
/// over a call's inside, into it, or out of the call holding a moment (<see cref="MomentSteps"/>), each shown as a past stop
/// as a snapshot is, the live stop one step past the newest; the program's own steps go forward through them meanwhile.</summary>
public sealed partial class DebugController
{
    /// <summary>Whether the programs debugged record their calls: the setting's (<see cref="AppSettings.RecordCalls"/>), which
    /// the window's Record Calls asks for (<see cref="RecordingAsked"/>).</summary>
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

    /// <summary>Record Calls asked turned on or off from the window (its toggle, Find Action, Restart to Record, an agent's
    /// start), for the window to put in the settings, which every window's debugger then follows.</summary>
    public event EventHandler<bool>? RecordingAsked;

    /// <summary>Asks for Record Calls on or off, saying so: through the settings where the window keeps them, else at once.</summary>
    public void AskRecording(bool on)
    {
        UiThread.Check();
        if (RecordingAsked is { } asked)
        {
            asked(this, on);
        }
        else
        {
            SetRecording(on);
        }
        Message?.Invoke(this, on ? DebuggingWords.RecordingOn : DebuggingWords.RecordingOff);
    }

    /// <summary>The stopped thread's timeline as last read, for the session and stop it was read at.</summary>
    private (DebugSession Session, int Stop, TimelineResponse Timeline)? timeline;

    /// <summary>The recorded moment shown as a past stop, by its number; null while the live stop or a snapshot is shown.</summary>
    public DapMoment? MomentShown { get; private set; }

    /// <summary>The past stop the frames and values show: a snapshot or a recorded moment; null for none.</summary>
    public TakenSnapshot? ShownPast => view.ShownSnapshot;

    /// <summary>What a timeline keeps, let go and left out, as the Timeline pane says it, after whether the program records now,
    /// for an agent.</summary>
    public string TimelineWords(TimelineResponse read) => $"{(read.Recording ? "Recording" : "Not recording now")}: {DebugModel.Said(read).English}";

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
    /// attached to as it ran or elsewhere), one recording already, or one only what started it starts again (a test run's
    /// host, a game Godot's editor plays); null where restarting it records its calls.</summary>
    public Words? WhyNotRestartToRecord() => NotLive() ?? Session!.Recordable ?? (Session.RecordsFromStart ? Refusals.RecordsAlready
        : TabOf(Session) is { StartedElsewhere: true } ? Refusals.RecordsFromItsStart : null);

    /// <summary>The recorder made ready for a program another program starts held for the debugger to attach to, where Record
    /// Calls is on: its region, which the attach takes (<see cref="DebugSession.AttachAsync"/>), and the variables that load
    /// it, which the starter adds to the program's environment, taken only by a process whose command line holds
    /// <paramref name="takes"/> where given; null where nothing records: Record Calls off, no recorder carried, a profiler of
    /// the program's own named, or no region made.</summary>
    public (RecorderRegion Region, IReadOnlyDictionary<string, string> Variables)? RecorderFor(IReadOnlyDictionary<string, string> environment, string? takes = null)
    {
        if (!RecordsCalls || CarriedFiles.Recorder is not { } library || RecorderRegion.ProfilerNamed(environment) || RecorderRegion.ProfilerNamed(OwnVariables()))
        {
            return null;
        }
        // The recorder opens it by its name, then the debugger as it attaches.
        if (RecorderRegion.Make(openers: 2, takes) is not { } region)
        {
            return null;
        }
        region.Set(RecorderLayout.States.Recording, true);
        region.Write32(RecorderLayout.Header.Limit, (uint)Math.Max(0, CallsASecond));
        return (region, region.Variables(library));
    }

    /// <summary>Passenger's own environment, which what it starts inherits beneath what it is given.</summary>
    private static Dictionary<string, string> OwnVariables() => Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value ?? string.Empty);

    /// <summary>Why Record Calls greys: the program chosen is one whose calls no run of it records (attached to, elsewhere, or
    /// another debugger's); null with none chosen, the choice then the next run's.</summary>
    public Words? WhyNotRecord() => Session is { State: not DebugState.Ended, Recordable: { } why } ? why : null;

    /// <summary>Says why a step back or forward went nowhere.</summary>
    private async Task SaidAsync(Task<Words?> stepping)
    {
        if (await stepping is { } why)
        {
            Message?.Invoke(this, why);
        }
    }

    /// <summary>A session as it begins records where Record Calls is on.</summary>
    private void RecordFromStart(DebugSession session)
    {
        if (RecordsCalls && session.Engine == DebugEngine.Managed)
        {
            Send(session.RecordAsync(true, CallsASecond));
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
        TimelineResponse now = await session.TimelineAsync(session.StoppedThread);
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
        return await session.TimelineAsync(session.StoppedThread, new TimelineArguments(Count: 0));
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
        view.ForgetTimeline();
        if (session is { State: DebugState.Paused, Engine: DebugEngine.Managed, HasRecorded: true })
        {
            Task<TimelineResponse?> read = ReadWindowAsync(session, new TimelineArguments(Count: DebugModel.MomentsRead));
            windowAtStop = (session, session.Stops, read);
            IdeErrors.Observe(read);
            FollowCalls(session);
        }
    }

    /// <summary>A window of the stopped thread's moments as the pane asks it (all of them for its filter), shown there while
    /// the stop stays; null where the debugger refused it.</summary>
    private async Task<TimelineResponse?> ReadWindowAsync(DebugSession session, TimelineArguments window)
    {
        UiThread.Check();
        int stop = session.Stops;
        TimelineResponse read;
        try
        {
            read = window.Count is null ? await TimelineAsync(session) : await session.TimelineAsync(session.StoppedThread, window);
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
        }
        return read;
    }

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

    /// <summary>Why a step back goes nowhere now (a program never told to record has recorded nothing; once the timeline is
    /// read, nothing it keeps is one the step goes to); null where it goes.</summary>
    private Words? WhyNotStepBack(MomentStep step) => NotPaused() ?? (Session!.Recordable is { } unrecordable ? unrecordable
        : RecordsCalls && !Session.RecordsFromStart ? Refusals.StartedUnrecorded
        : !Session.HasRecorded ? Refusals.NothingRecorded
        : ReadAtStop is { Moments.Count: 0 } && RecordsCalls ? null
        : ReadAtStop is { } read ? NowhereBack(read, step)
        : null);

    /// <summary>Why a step forward goes nowhere now: the live stop is shown; null where it goes.</summary>
    private Words? WhyNotStepForward() => NotPaused() ?? (MomentShown is null ? Refusals.LiveStop : null);

    /// <summary>Where the moment shown stands in a timeline and its depth, the live stop's past its newest moment.</summary>
    private (int At, int Depth) ShownIn(TimelineResponse read) =>
        MomentShown is { } shown ? (IndexOf(read.Moments, shown), shown.Depth) : (read.Moments.Count, read.StopDepth);

    /// <summary>Why a step back from what is shown goes nowhere in a timeline; null where it goes.</summary>
    private Words? NowhereBack(TimelineResponse read, MomentStep step)
    {
        (int at, int depth) = ShownIn(read);
        return read.Moments.Count == 0 ? Refusals.NothingRecorded
            : at == 0 ? Refusals.EarliestMoment
            : MomentSteps.Back(read.Moments, at, depth, step) is not null ? null
            : step == MomentStep.Out ? Refusals.NoCallHolding : Refusals.EarliestAtDepth;
    }

    /// <summary>Shows the moment a step back goes to from the one shown (from the live stop, before it); refused, says why.</summary>
    public Task<Words?> StepBackAsync(MomentStep step) => InTurnAsync(async () =>
    {
        UiThread.Check();
        if (WhyNotStepBack(step) is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        if (NowhereBack(read, step) is { } nowhere)
        {
            return nowhere;
        }
        (int at, int depth) = ShownIn(read);
        await ShowMomentAsync(session, read.Moments[MomentSteps.Back(read.Moments, at, depth, step)!.Value]);
        return null;
    });

    /// <summary>Shows the moment a step forward goes to from the one shown, or the live stop past the newest; refused, says why.</summary>
    public Task<Words?> StepForwardAsync(MomentStep step) => InTurnAsync(async () =>
    {
        UiThread.Check();
        if (WhyNotStepForward() is { } why)
        {
            return why;
        }
        DebugSession session = Session!;
        TimelineResponse read = await TimelineAsync(session);
        (int at, int depth) = ShownIn(read);
        int to = MomentSteps.Forward(read.Moments, at, depth, step);
        if (to >= read.Moments.Count)
        {
            await BackToLiveAsync();
            return null;
        }
        await ShowMomentAsync(session, read.Moments[to]);
        return null;
    });

    /// <summary>A step through the recording once the one before it has shown where it went.</summary>
    private async Task<Words?> InTurnAsync(Func<Task<Words?>> step)
    {
        Task before = timeStep;
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        timeStep = done.Task;
        try
        {
            await before;
            return await step();
        }
        finally
        {
            done.SetResult();
        }
    }

    /// <summary>A step from the stop: from a recorded moment shown, forward through the recording as far as it goes (to the
    /// live stop past the newest); else the program's own.</summary>
    private Task StepAsync(MomentStep step, Func<DebugSession, Task> live, Words verb) =>
        MomentShown is null ? ResumeAsync(live, verb) : SaidAsync(StepForwardAsync(step));

    /// <summary>Why a step goes nowhere now: from a recorded moment, as a step forward through the recording; else from the stop.</summary>
    private Words? WhyNotStep() => MomentShown is null ? NotSteppable() : WhyNotStepForward();

    /// <summary>Where the program goes on from while a past stop (a recorded moment, a snapshot) is shown, said as it goes:
    /// the live stop.</summary>
    private void SayGoingOnFromLive()
    {
        if (ShownPast is not null && Stop?.Top is { } top)
        {
            string place = top.Source?.Path is { } path ? $"{Path.GetFileName(path)}:{top.Line}" : top.Name;
            Message?.Invoke(this, DebuggingWords.GoingOnFromLiveStop(place));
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

    /// <summary>A recorded moment shown as a past stop: its frames, its values as they were, its place gone to; one asked
    /// for after it while it is read is shown in its place.</summary>
    public async Task ShowMomentAsync(DebugSession session, DapMoment moment)
    {
        UiThread.Check();
        momentAsked = moment.Index;
        SnapshotEvent read = await session.MomentAsync(moment.Index);
        if (session != Session || session.State != DebugState.Paused || momentAsked != moment.Index)
        {
            return;
        }
        string place = moment.Place.Source?.Path is { } path ? $"{Path.GetFileName(path)}:{moment.Place.Line}" : moment.Place.Name;
        TimelineResponse? known = view.TimelineRead ?? (timeline is { } whole && whole.Session == session && whole.Stop == session.Stops ? whole.Timeline : null);
        ShowSnapshot(new TakenSnapshot(read, place, TabOf(session)?.Name ?? session.Program, moment.Index, moment)
        {
            Recorded = known?.Recorded,
            StoppedAt = known?.StoppedAt,
            StopThread = session.StoppedThread,
        });
        MomentShown = moment;
        view.ShowMoment(moment);
        MarkShown();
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
}
