using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Passenger.Core;

public static partial class ChildProcesses
{
    /// <summary>The starts whose programs take being asked to end (<see cref="TakesAsking"/>).</summary>
    private static readonly ConditionalWeakTable<ProcessStartInfo, object> Asking = new();

    /// <summary>Has a start make a program that can be asked to end (<see cref="AskToEnd"/>): on Windows in a console process
    /// group of its own, so what asks it reaches it and what it starts, and none of the other children sharing its console.</summary>
    public static ProcessStartInfo TakesAsking(ProcessStartInfo start)
    {
        if (OperatingSystem.IsWindows())
        {
            start.CreateNewProcessGroup = true;
        }
        Asking.AddOrUpdate(start, start);
        return start;
    }

    /// <summary>Whether the program a start made can be asked to end (<see cref="TakesAsking"/>).</summary>
    public static bool CanAsk(ProcessStartInfo start) => Asking.TryGetValue(start, out _);

    /// <summary>Asks a program to end as Ctrl+C in its console does: on macOS and Linux SIGINT to its process group; on Windows
    /// its windows closed, or, showing none, Ctrl+Break to its console process group, a batch file's input closed too, whose
    /// question would wait for an answer. However it then exits, it did not fail. False where its start takes no asking
    /// (<see cref="TakesAsking"/>), nothing hears it, or, on Windows, it is PowerShell, which Ctrl+Break breaks into its
    /// debugger, waiting there: only <see cref="Kill"/> ends it then.</summary>
    public static bool AskToEnd(Process process, ProcessStartInfo start)
    {
        if (!CanAsk(start) || !DotnetProcesses.Runs(process))
        {
            return false;
        }
        Ending(process);
        if (!OperatingSystem.IsWindows())
        {
            return Lifeline.Interrupt(process.Id);
        }
        if (AppWindows.Close(process.Id, OwnStreams.TryGetValue(process, out PipedProcess? own) ? own.Desktop : null))
        {
            return true;
        }
        if (ShellKinds.Of(start.FileName) == ShellKind.PowerShell)
        {
            return false;
        }
        bool asked = SharedConsole.Break(process.Id);
        if (asked && WindowsCommandLine.IsBatch(start.FileName))
        {
            CloseInput(process);
        }
        return asked;
    }

    /// <summary><see cref="AskToEnd(Process, ProcessStartInfo)"/> of a program taken on (<see cref="Adopt"/>) on macOS and
    /// Linux, by its id: the terminal's, whose session and process group it leads.</summary>
    public static bool AskToEnd(int processId, ProcessStartInfo start)
    {
        if (!CanAsk(start) || OperatingSystem.IsWindows())
        {
            return false;
        }
        EndedHere[processId] = 0;
        return Lifeline.Interrupt(processId);
    }

    /// <summary>Asks a program another of Passenger's own processes started (the debug adapter its debuggee) to end, as
    /// <see cref="AskToEnd(Process, ProcessStartInfo)"/> asks a child: on Windows its windows, on the <paramref name="desktop"/>
    /// made for it if any, or the console process group it was started in; on macOS and Linux it and what it started, one by
    /// one, as they share the starter's group. False where nothing is there to hear it.</summary>
    public static bool AskStarted(int program, string? desktop = null)
    {
        if (OperatingSystem.IsWindows())
        {
            return AppWindows.Close(program, desktop) || SharedConsole.Break(program);
        }
        IReadOnlyList<int> started = DotnetProcesses.UnderInGroup(program);
        bool asked = Libc.Signal(program, Interrupt) == 0;
        foreach (int each in started)
        {
            _ = Libc.Signal(each, Interrupt);
        }
        return asked;
    }

    /// <summary>Held for the process's life where <see cref="TakeInterruptBack"/> took SIGINT back.</summary>
    private static PosixSignalRegistration? interrupts;

    /// <summary>Has the programs this process starts hear <see cref="AskToEnd(Process, ProcessStartInfo)"/> where it was itself
    /// started with SIGINT ignored, as a shell's script starts what it runs in the background (<c>&amp;</c>): every program
    /// started inherits that, and would run on past Ctrl+C until it is killed. The process passes over the signal as it did.
    /// The first thing a program does, as .NET reads what is ignored once, as it first starts or hears anything.</summary>
    public static void TakeInterruptBack()
    {
        if (OperatingSystem.IsWindows() || !Libc.Ignores(Interrupt))
        {
            return;
        }
        Libc.HearByDefault(Interrupt);
        interrupts = PosixSignalRegistration.Create(PosixSignal.SIGINT, heard => heard.Cancel = true);
    }

    /// <summary>SIGINT, on macOS and Linux alike.</summary>
    internal const int Interrupt = 2;
}
