using System.Globalization;
using Passenger.Core;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>The end of a program attached to on macOS and Linux whose parent never collects it: it stays, a zombie, which the
/// runtime's debugging library takes for a running process, so it never says the program exited and waits for good for what
/// it asks of it (#3825). The debugger looks for itself, and says the exit in the runtime's place: to the client at once too, as
/// a question the program's end caught under way holds the engine's lock for good.</summary>
public partial class ManagedDebugger
{
    private static readonly TimeSpan LooksEvery = TimeSpan.FromMilliseconds(250);

    /// <summary>How long the runtime has to say of itself that the program exited, which it looks for as often.</summary>
    private static readonly TimeSpan RuntimeSays = TimeSpan.FromSeconds(1);

    /// <summary>Whether the exit was said in the runtime's place, which holds the program for running still: ICorDebug then
    /// refuses to be shut down, and goes with the adapter.</summary>
    private volatile bool _exitUnheard;

    private readonly TaskCompletionSource _unanswering = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends once the program is known to be gone and what was asked of the runtime before had its time to return: a
    /// request still waiting for the engine's lock then waits for nothing.</summary>
    public Task Unanswering => _unanswering.Task;

    /// <summary>Looks for the end of the program being attached to until it is told, a session that waits to end too: from before the
    /// runtime is asked to take hold of it, which waits seconds for one that has gone.</summary>
    private void WatchAttachedEnd(int id)
    {
        if (!OperatingSystem.IsWindows() && !_launched && !_throughRelay)
        {
            // Not held: it lasts as long as the session does.
            UnawaitedWork.Observe(BackgroundWork.Unheld(async () =>
            {
                while (!_exited.IsSet)
                {
                    if (_process is null && !DotnetProcesses.Runs(id))
                    {
                        await Task.Delay(RuntimeSays).ConfigureAwait(false);
                        if (_process is null)
                        {
                            // The attach fails of itself, and says why.
                            _unanswering.TrySetResult();
                            return;
                        }
                    }
                    await HearAttachedEndAsync().ConfigureAwait(false);
                    await Task.Delay(LooksEvery).ConfigureAwait(false);
                }
                if (_exitUnheard)
                {
                    // Not waited for: the client takes no event before an attach under way is answered, which it may never be.
                    UnawaitedWork.Observe(BackgroundWork.Unheld(async () =>
                    {
                        await ReportExitAsync(null).ConfigureAwait(false);
                        ReportTerminated();
                    }));
                    await Task.Delay(RuntimeSays).ConfigureAwait(false);
                    _unanswering.TrySetResult();
                }
            }));
        }
    }

    /// <summary>Says the program attached to exited, where it has and the runtime doesn't say so in its time.</summary>
    private async Task HearAttachedEndAsync()
    {
        if (OperatingSystem.IsWindows() || _launched || _throughRelay || _attachedId is not (> 0 and var id) || _process is not { } process
            || _exited.IsSet || DotnetProcesses.Runs(id))
        {
            return;
        }
        Deadline until = Deadline.In(RuntimeSays);
        while (!_exited.IsSet && !until.Passed)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20)).ConfigureAwait(false);
        }
        if (!_exited.IsSet)
        {
            _exitUnheard = true;
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Process {id} has ended and its parent has not collected it, so the runtime takes it for running: its exit is said here"));
            QueueEvent(this, new ExitProcessCorDebugManagedCallbackEventArgs(process));
        }
    }
}
