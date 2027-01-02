using Microsoft.Win32.SafeHandles;
using Passenger.Core;
using Porta.Pty;

namespace Passenger.Terminal;

/// <summary>A program in a pseudo-terminal, as a <see cref="TerminalSession"/> runs it: on macOS one of Passenger's own
/// (<see cref="MacPseudoTerminal"/>), elsewhere Porta.Pty's.</summary>
internal interface IPseudoTerminal : IDisposable
{
    int Pid { get; }

    /// <summary>The program's output; its read ends once every other end of the pseudo-terminal has closed.</summary>
    Stream ReaderStream { get; }

    Stream WriterStream { get; }

    /// <summary>Raised once, on any thread, as the program ends, with its exit code: 0 for one a signal ended.</summary>
    event EventHandler<int>? Exited;

    bool HasExited { get; }

    int ExitCode { get; }

    /// <summary>The signal that ended the program on macOS and Linux, once it has ended; 0 for any other end.</summary>
    int ExitSignal { get; }

    /// <summary>Lets the program begin, once something reads its output: a program started held waits until then.</summary>
    void LetRun();

    /// <summary>On Windows, a handle of the caller's own to the job that holds the program and what it started, which ends
    /// them once every handle to it has closed; null elsewhere, or where Windows gives none.</summary>
    SafeFileHandle? Job() => null;

    void Resize(int columns, int rows);

    void Kill();
}

/// <summary>The pseudo-terminals a <see cref="TerminalSession"/> starts its program in.</summary>
internal static class PseudoTerminals
{
    public static async Task<IPseudoTerminal> StartAsync(PtyOptions options) =>
        OperatingSystem.IsMacOS() ? MacPseudoTerminal.Start(options) : new Ported(await PtyProvider.SpawnAsync(options, CancellationToken.None));

    /// <summary>Porta.Pty's, which lets its program run from its start.</summary>
    private sealed class Ported : IPseudoTerminal
    {
        private readonly IPtyConnection connection;

        public Ported(IPtyConnection connection)
        {
            this.connection = connection;
            connection.ProcessExited += (_, e) => Exited?.Invoke(this, e.ExitCode);
        }

        public event EventHandler<int>? Exited;

        public int Pid => connection.Pid;

        public Stream ReaderStream => connection.ReaderStream;

        public Stream WriterStream => connection.WriterStream;

        public bool HasExited => connection.WaitForExit(0);

        public int ExitCode => connection.ExitCode;

        public int ExitSignal => connection.ExitSignal;

        public void LetRun()
        {
        }

        public void Resize(int columns, int rows) => connection.Resize(columns, rows);

        public SafeFileHandle? Job() => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)
            && connection is Porta.Pty.Windows.PseudoConsoleConnection { handles.JobObjectHandle: { } job }
                && Kernel32.Duplicate(job.DangerousGetHandle(), inherited: false) is { } copy ? new SafeFileHandle(copy, ownsHandle: true) : null;

        public void Kill() => connection.Kill();

        public void Dispose() => connection.Dispose();
    }
}
