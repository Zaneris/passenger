using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>The time the debugger holds the program: from each event the runtime stops it for, or a stop asked of it, to the
/// continue that lets its own code run again, every evaluation between held too. A recorded call's time, how long before the
/// stop a moment was and how long the program ran to a stop are the program's own, those holds left out
/// (<see cref="RecorderClock"/>, <see cref="RanToStop"/>).</summary>
public partial class ManagedDebugger
{
    private readonly ProgramHolds _holds = new();

    /// <summary>When the program was last set going, by its start or the client's continue or step from the stop shown, and
    /// the time held before then; null from a stop until it goes on.</summary>
    private (long At, long Held)? _setGoing;

    /// <summary>Whether the holds are timed: wherever the program records, and else everywhere but through a device's relay,
    /// where the two questions a continue asks to time one cross to the device and back.</summary>
    private bool TimesHolds => _recorder is not null || !_throughRelay;

    /// <summary>The program stands held from now, for an event <paramref name="heard"/> or a stop asked of it, where holds
    /// are timed.</summary>
    private void HoldBegins(bool heard = false)
    {
        if (TimesHolds)
        {
            _holds.Stopped(Stopwatch.GetTimestamp(), heard);
        }
    }

    /// <summary>An evaluation on the thread lets every thread go, as the person asked: the program's own code runs again on
    /// the others, so its hold ends as the continue is asked, that thread held apart until the evaluation's end, where holds
    /// are timed.</summary>
    private void GoesButOn(ICorDebugThread thread)
    {
        if (TimesHolds)
        {
            _holds.WentBut(thread.Id, Stopwatch.GetTimestamp());
        }
    }

    /// <summary>Stops the running program (ICorDebug's Stop), its hold from now.</summary>
    private int TryStopProgram(ICorDebugProcess process)
    {
        HoldBegins();
        return process.TryStop(0);
    }

    private void StopProgram(ICorDebugProcess process) => Marshal.ThrowExceptionForHR(TryStopProgram(process));

    /// <summary>Lets the program go (ICorDebug's Continue): where its own code runs again (no evaluation under way but one run
    /// with every thread let go), no queued event handed over in its place and no other stop holding it, its hold ends as the
    /// continue is asked, where holds are timed, each thread an evaluation was left running on held apart. A continue may answer
    /// once the program ran to its next event (on Linux), heard then or later (<see cref="ProgramHolds.Unseen"/>). With nothing
    /// recorded, whose records alone ask when each hold was, the holds are summed as they end.</summary>
    private int TryContinueProgram(ICorDebugProcess process)
    {
        bool lets = TimesHolds && (!EvalStatus.IsRunning || EvalStatus.LetThreadsRun) && !(process.TryHasQueuedCallbacks(null!, out bool queued) is Cor.S_OK && queued);
        long asked = Stopwatch.GetTimestamp();
        int result = process.TryContinue(false);
        if (lets && result is Cor.S_OK && (process.TryIsRunning(out bool running) is Cor.S_OK && running || _holds.StoppedSince(asked)))
        {
            _holds.Went(asked);
            foreach (int left in EvalStatus.Abandoned.Keys)
            {
                _holds.WentBut(left, asked);
            }
            if (_recorder is null)
            {
                _holds.Fold();
            }
        }
        else if (lets && result is Cor.S_OK)
        {
            _holds.Unseen(asked, EvalStatus.Abandoned.Keys);
        }
        else if (TimesHolds)
        {
            _holds.StillHeld();
        }
        return result;
    }

    private void ContinueProgram(ICorDebugProcess process) => Marshal.ThrowExceptionForHR(TryContinueProgram(process));

    /// <summary>The program is set going from now: by its start, or from the stop shown.</summary>
    private void SetGoing()
    {
        long now = Stopwatch.GetTimestamp();
        _setGoing = (now, _holds.HeldBefore(now));
    }

    /// <summary>How long the program ran of its own from when it was last set going to the stop it stands at, and how long
    /// the debugger held it meanwhile (a condition's evaluation, a module's event), which is left out; null where it was set
    /// going by nothing since the last stop told (a Set Next Statement's), and where holds are not timed.</summary>
    private (TimeSpan Ran, TimeSpan Held)? RanToStop()
    {
        if (!TimesHolds || _setGoing is not (long from, long heldThen))
        {
            return null;
        }
        long stopped = _holds.Since ?? Stopwatch.GetTimestamp();
        long held = Math.Max(0, _holds.HeldBefore(stopped) - heldThen);
        long ran = Math.Max(0, stopped - from - held);
        return (Stopwatch.GetElapsedTime(0, ran), Stopwatch.GetElapsedTime(0, held));
    }

    /// <summary>When the program stopped, as a moment's time says it, where it stands stopped and records.</summary>
    private MomentTime? StoppedTime() => _recorder is { } region && _holds.Since is long since ? RecorderClock.Of(region, _holds).AtTimestamp(since) : null;

    /// <summary>When the program stopped for the event being handled, as a moment's time says it.</summary>
    private MomentTime HeldTime() => _recorder is { } region ? RecorderClock.Of(region, _holds).AtTimestamp(_holds.Since ?? Stopwatch.GetTimestamp())
        : new MomentTime(DateTimeOffset.Now, TimeSpan.Zero, TimeSpan.Zero);
}
