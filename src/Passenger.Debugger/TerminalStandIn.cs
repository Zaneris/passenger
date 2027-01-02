using System.Buffers.Binary;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Models;

namespace Passenger.Debugger;

/// <summary>A program debugged in the client's terminal that only the debugger can start: the terminal is asked for this
/// adapter's own program in its place (<see cref="KeepAsync"/>), which does nothing but keep the terminal's console, the
/// debugged program is started on that console, and the stand-in ends with its exit code as it ends. So the terminal has
/// one program to wait for, and says how it ended.</summary>
[SupportedOSPlatform("windows")]
public sealed class TerminalStandIn : IDisposable
{
    /// <summary>How long the stand-in has to say it runs, once the client has started it.</summary>
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(30);

    private readonly NamedPipeServerStream kept;

    private TerminalStandIn(NamedPipeServerStream kept, int processId)
    {
        this.kept = kept;
        ProcessId = processId;
    }

    /// <summary>The stand-in's own process, whose console the terminal's is.</summary>
    public int ProcessId { get; }

    /// <summary>Has the client start a stand-in for a launch by <paramref name="ask"/>, and waits until it runs.</summary>
    internal static async Task<TerminalStandIn> StartAsync(LaunchInfo launch, Func<LaunchInfo, Task<int>> ask, CancellationToken sessionEnded)
    {
        string name = $"passenger-terminal-{Guid.NewGuid():N}";
        NamedPipeServerStream kept = new(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            int processId = await ask(new LaunchInfo
            {
                LaunchRequestConsoleType = launch.LaunchRequestConsoleType,
                Cwd = launch.Cwd,
                Program = Environment.ProcessPath!,
                StopAtEntry = false,
                Arguments = [Assembly.GetEntryAssembly()!.Location, AdapterFlags.KeepTerminal + name],
                Env = [],
                StandsInFor = launch.Program,
            }).ConfigureAwait(false);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(sessionEnded);
            limit.CancelAfter(Waits.Of(StartLimit));
            try
            {
                await kept.WaitForConnectionAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!sessionEnded.IsCancellationRequested)
            {
                throw new DebuggerException(DebuggerWords.TerminalNotStarted(Path.GetFileName(launch.Program), Durations.Words(StartLimit)));
            }
            return new TerminalStandIn(kept, processId);
        }
        catch
        {
            await kept.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The stand-in's own run: keeps the console it was started in until the pipe named tells the program's exit
    /// code, which it answers, or the debugger has gone, passing over the Ctrl+C that is the program's to take.</summary>
    public static async Task<int> KeepAsync(string pipe)
    {
        using PosixSignalRegistration interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, signal => signal.Cancel = true);
        using PosixSignalRegistration quit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, signal => signal.Cancel = true);
        await using NamedPipeClientStream debugger = new(".", pipe, PipeDirection.In, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await debugger.ConnectAsync(Waits.Of(StartLimit), CancellationToken.None).ConfigureAwait(false);
        byte[] code = new byte[sizeof(int)];
        int read = await debugger.ReadAtLeastAsync(code, code.Length, throwOnEndOfStream: false).ConfigureAwait(false);
        return read == code.Length ? BinaryPrimitives.ReadInt32LittleEndian(code) : -1;
    }

    /// <summary>Has the stand-in end as the program did; -1 for one whose exit code is not known.</summary>
    internal void End(int? code)
    {
        byte[] told = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(told, code ?? -1);
        try
        {
            kept.Write(told);
        }
        catch (IOException)
        {
            // The stand-in has gone, its terminal closed.
        }
        Dispose();
    }

    /// <summary>Lets the stand-in go: with no exit code told, its terminal's program ends with -1.</summary>
    public void Dispose() => kept.Dispose();
}
