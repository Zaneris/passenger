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
    /// <summary>Whether the programs debugged record their calls: the window's choice, off as Passenger starts.</summary>
    public bool RecordsCalls { get; private set; }

    /// <summary>The stopped thread's timeline as last read, for the session and stop it was read at.</summary>
    private (DebugSession Session, int Stop, TimelineResponse Timeline)? timeline;

    /// <summary>The recorded moment shown as a past stop, by its number; null while the live stop or a snapshot is shown.</summary>
    public DapMoment? MomentShown { get; private set; }

    /// <summary>The past stop the frames and values show: a snapshot or a recorded moment; null for none.</summary>
    public TakenSnapshot? ShownPast => view.ShownSnapshot;

    /// <summary>What a timeline keeps, let go and cost, as the Timeline tab says it.</summary>
    public string TimelineWords(TimelineResponse read) => DebugModel.Said(read).English;

    /// <summary>Turns recording on or off for every program debugged now and those started after.</summary>
    public void SetRecording(bool on)
    {
        UiThread.Check();
        RecordsCalls = on;
        view.ShowRecording(on);
        foreach (DebugTab tab in view.Sessions)
        {
            if (tab.Session is { Engine: DebugEngine.Managed, State: not DebugState.Ended } session)
            {
                Send(session.RecordAsync(on));
            }
        }
        Message?.Invoke(this, on ? DebuggingWords.RecordingOn : DebuggingWords.RecordingOff);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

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
            Send(session.RecordAsync(true));
        }
    }

    /// <summary>The stopped thread's timeline, read once a stop; refused where the session's debugger records no calls.</summary>
    public async Task<TimelineResponse> TimelineAsync(DebugSession session)
    {
        UiThread.Check();
        if (session.Engine != DebugEngine.Managed)
        {
            throw new RefusedException(Refusals.RecordsDotnet);
        }
        if (timeline is { } read && read.Session == session && read.Stop == session.Stops)
        {
            if (session == Session)
            {
                view.ShowTimeline(read.Timeline, MomentShown);
            }
            return read.Timeline;
        }
        int stop = session.Stops;
        TimelineResponse now = await session.TimelineAsync(session.StoppedThread);
        timeline = (session, stop, now);
        if (session == Session && session.Stops == stop && session.State == DebugState.Paused)
        {
            view.ShowTimeline(now, MomentShown);
        }
        return now;
    }

    /// <summary>The Timeline tab follows the chosen session: at a stop its moments read anew while the tab shows (let go
    /// until it is shown otherwise), and none while the program runs, has ended or is another debugger's.</summary>
    private void FollowTimeline(DebugSession? session)
    {
        MomentShown = null;
        view.ForgetTimeline();
        if (timeline?.Session.State == DebugState.Ended)
        {
            timeline = null;
        }
        if (view.IsTimelineShown && session is { State: DebugState.Paused, Engine: DebugEngine.Managed })
        {
            IdeErrors.Observe(TimelineAsync(session));
        }
    }

    /// <summary>The step through the recording under way, which the next waits for, so each press goes on from where the
    /// last went.</summary>
    private Task timeStep = Task.CompletedTask;

    /// <summary>The stopped thread's timeline as read at this stop; null until it is read.</summary>
    private TimelineResponse? ReadAtStop => timeline is { } read && Session is { } now && read.Session == now && read.Stop == now.Stops ? read.Timeline : null;

    /// <summary>Why a step back goes nowhere now (a program never told to record has recorded nothing; once the timeline is
    /// read, nothing it keeps is one the step goes to); null where it goes.</summary>
    private Words? WhyNotStepBack(MomentStep step) => NotPaused() ?? (Session!.Engine != DebugEngine.Managed ? Refusals.RecordsDotnet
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

    /// <summary>A recorded moment shown as a past stop: its frames, its values as they were, its place gone to.</summary>
    public async Task ShowMomentAsync(DebugSession session, DapMoment moment)
    {
        UiThread.Check();
        SnapshotEvent read = await session.MomentAsync(moment.Index);
        if (session != Session || session.State != DebugState.Paused)
        {
            return;
        }
        string place = moment.Place.Source?.Path is { } path ? $"{Path.GetFileName(path)}:{moment.Place.Line}" : moment.Place.Name;
        ShowSnapshot(new TakenSnapshot(read, place, TabOf(session)?.Name ?? session.Program, moment.Index, moment));
        MomentShown = moment;
        view.ShowTimeline(null, moment);
        Message?.Invoke(this, view.ShownSnapshot?.Said ?? Words.Verbatim(string.Empty));
    }

    /// <summary>The live stop shown again in place of a recorded moment.</summary>
    public async Task BackToLiveAsync()
    {
        UiThread.Check();
        if (Session is { State: DebugState.Paused } session)
        {
            await DescribeStop(session);
        }
    }

    /// <summary>A stop shown live: no recorded moment is.</summary>
    private void LeaveMoment()
    {
        MomentShown = null;
        view.ShowTimeline(null, null);
    }
}
