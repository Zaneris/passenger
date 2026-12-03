using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>The time the debugger holds the program: from each event the runtime stops it for, or a stop asked of it, to the
/// continue that lets its own code run again, every evaluation between held too. A recorded call's time and how long before
/// the stop a moment was are the program's own, those holds left out (<see cref="RecorderClock"/>).</summary>
public partial class ManagedDebugger
{
    private readonly ProgramHolds _holds = new();

    /// <summary>The program stands held from now, for an event or a stop asked of it; timed only where it records.</summary>
    private void HoldBegins()
    {
        if (_recorder is not null)
        {
            _holds.Stopped(Stopwatch.GetTimestamp());
        }
    }

    /// <summary>Stops the running program (ICorDebug's Stop), its hold from now.</summary>
    private int TryStopProgram(ICorDebugProcess process)
    {
        HoldBegins();
        return process.TryStop(0);
    }

    private void StopProgram(ICorDebugProcess process) => Marshal.ThrowExceptionForHR(TryStopProgram(process));

    /// <summary>Lets the program go (ICorDebug's Continue): where its own code runs again, no evaluation under way, no queued
    /// event handed over in its place and no other stop holding it, its hold ends as the continue is asked; timed only where
    /// it records. A continue may answer once the program has run to its next event (on Linux), which held it again.</summary>
    private int TryContinueProgram(ICorDebugProcess process)
    {
        bool lets = _recorder is not null && !EvalStatus.IsRunning && !(process.TryHasQueuedCallbacks(null!, out bool queued) is Cor.S_OK && queued);
        long asked = Stopwatch.GetTimestamp();
        int result = process.TryContinue(false);
        if (lets && result is Cor.S_OK && (process.TryIsRunning(out bool running) is Cor.S_OK && running || _holds.StoppedSince(asked)))
        {
            _holds.Went(asked);
        }
        return result;
    }

    private void ContinueProgram(ICorDebugProcess process) => Marshal.ThrowExceptionForHR(TryContinueProgram(process));

    /// <summary>When the program stopped, as a moment's time says it, where it stands stopped and records.</summary>
    private MomentTime? StoppedTime() => _recorder is { } region && _holds.Since is long since ? RecorderClock.Of(region, _holds).AtTimestamp(since) : null;

    /// <summary>When the program stopped for the event being handled, as a moment's time says it.</summary>
    private MomentTime HeldTime() => _recorder is { } region ? RecorderClock.Of(region, _holds).AtTimestamp(_holds.Since ?? Stopwatch.GetTimestamp())
        : new MomentTime(DateTimeOffset.Now, TimeSpan.Zero, TimeSpan.Zero);
}
