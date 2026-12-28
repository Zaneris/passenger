using System.Globalization;
using System.Text;
using Passenger.Core;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>.NET 11's debugging library ends its debugger on macOS and Linux as the program ends (dotnet/runtime#139290, mended
/// in .NET 12): it lets go of its pipe to the program without noting so, and writes to none where its reader has not yet seen
/// the pipe's end, always so where a process the program started still runs, having the pipe from it. Two things keep it from
/// that: a writing end of the pipe held here, so its reader sees no end, and its exit callback never returned from, so it takes
/// nothing down. Both go with the adapter.</summary>
public partial class ManagedDebugger
{
    /// <summary>The .NET whose library does so.</summary>
    private const int EndsItsDebugger = 11;

    private int _runtimePipe = -1;

    /// <summary>Whether the runtime's thread stays in its exit callback, so ICorDebug is never shut down.</summary>
    private bool KeepsRuntimeExit => _callbacks.ExitHeard is not null;

    /// <summary>Holds the pipe and the callback once the program's runtime says it is that one, by when it is connected.</summary>
    private unsafe void KeepFromRuntimeExit()
    {
        if (OperatingSystem.IsWindows() || _throughRelay || CilValue.RuntimeVersion != EndsItsDebugger || KeepsRuntimeExit
            || _process?.TryGetID(out uint id) is not Cor.S_OK)
        {
            return;
        }
        _callbacks.ExitHeard = () => Thread.Sleep(Timeout.Infinite);
        if (RuntimeFiles.Of((int)id, Path.GetTempPath()) is { } files)
        {
            fixed (byte* answers = Encoding.UTF8.GetBytes(files.Answers + '\0'))
            {
                _runtimePipe = Libc.Open(answers, Libc.WriteOnly | Libc.NonBlocking | Libc.ClosedOnExec);
            }
        }
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The runtime's pipe is {(_runtimePipe < 0 ? "not " : "")}held for its end"));
    }

    /// <summary>Lets go of the pipe of a program that runs on, whose runtime then sees its debugger gone.</summary>
    private void LetGoOfRuntimePipe()
    {
        if (Interlocked.Exchange(ref _runtimePipe, -1) is >= 0 and int held)
        {
            _ = Libc.Close(held);
        }
        _callbacks.ExitHeard = null;
    }
}
