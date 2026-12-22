using System.Diagnostics;
using System.Runtime.CompilerServices;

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

    /// <summary>Asks a program to end as Ctrl+C in its console does, so it stops as it means to: on macOS and Linux SIGINT to
    /// its process group, as a terminal sends it; on Windows its windows closed, as a person closes them, or, showing none,
    /// Ctrl+Break to its console process group, a batch file's input closed too, whose question whether to go on it would
    /// wait to have answered. However it then exits, it did not fail. False where its start takes no asking
    /// (<see cref="TakesAsking"/>) or nothing is there to hear it: only <see cref="Kill"/> ends it then.</summary>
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
        if (AppWindows.Close(process.Id, OwnStreams.TryGetValue(process, out OwnDesktopStart? own) ? own.Desktop : null))
        {
            return true;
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

    /// <summary>SIGINT, on macOS and Linux alike.</summary>
    internal const int Interrupt = 2;
}
