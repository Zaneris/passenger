using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>A .NET Framework program debugged by its runtime's own ICorDebug, which starts it itself, held from its first
/// managed code, or attaches to one that runs. That interface's library loads only into a process of its program's
/// processor.</summary>
[SupportedOSPlatform("windows")]
internal static class FrameworkDebugging
{
    /// <summary>CLSID_CLRDebuggingLegacy, whose object is the runtime's own ICorDebug.</summary>
    private static readonly Guid DebuggingClass = new("DF8395B5-A4BA-450B-A77C-A9A47762C520");

    /// <summary>How long a program just started has to load the runtime it asks for.</summary>
    private static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(30);

    /// <summary>The runtime of .NET Framework 4, which every later one runs as.</summary>
    private const string Version4 = "v4.";

    /// <summary>The runtime of .NET Framework's a program asks for by its own header, or 4's for a native one that
    /// <paramref name="hosts"/> it; null for one that is none of its programs.</summary>
    public static DebuggedRuntime? Of(string program, bool hosts = false) =>
        (FrameworkRuntimes.Of(program) ?? (hosts ? FrameworkRuntimes.Version4 : null)) is { } version ? DebuggedRuntime.NetFramework(version) : null;

    /// <summary>The runtime of .NET Framework's to attach to in a process: the one that runs in it, else, where the program
    /// itself asks for one and has only just started, that one once it is loaded; null for a process of neither.</summary>
    public static async Task<DebuggedRuntime?> AttachableAsync(Process process, CancellationToken sessionEnded)
    {
        Deadline until = Deadline.In(LoadLimit);
        while (true)
        {
            if (FrameworkRuntimes.In(process) is { } running)
            {
                return DebuggedRuntime.NetFramework(running);
            }
            if (Kernel32.ExecutableOf(process.Id) is not { } program || FrameworkRuntimes.Of(program) is null || until.Passed || !DotnetProcesses.Runs(process))
            {
                return null;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(20), sessionEnded).ConfigureAwait(false);
        }
    }

    /// <summary>A runtime's own ICorDebug, made ready to tell <paramref name="callbacks"/>; refused for one before .NET
    /// Framework 4.</summary>
    public static unsafe ICorDebug Debugging(DebuggedRuntime runtime, ICorDebugManagedCallback callbacks)
    {
        if (runtime.FrameworkVersion is not { } version || !version.StartsWith(Version4, StringComparison.Ordinal))
        {
            throw new DebuggerException(DebuggerWords.FrameworkTooOld(runtime.FrameworkVersion ?? string.Empty));
        }
        nint made = FrameworkRuntimes.Interface(version, DebuggingClass, typeof(ICorDebug).GUID);
        ICorDebug corDebug = InterfacePointers<ICorDebug>.ConvertToManaged((void*)made)!;
        Marshal.Release(made);
        corDebug.Initialize();
        corDebug.SetManagedHandler(callbacks);
        return corDebug;
    }

    /// <summary>Starts a program under its runtime's ICorDebug, which has hold of it before its first managed code runs: what
    /// <see cref="PipedStart"/> starts it by, its process of ICorDebug's in <paramref name="held"/>.</summary>
    public static unsafe PipedStart.Create Starting(ICorDebug corDebug, string program, StrongBox<ICorDebugProcess> held) => (commandLine, flags, environment, folder, startup) =>
    {
        NativeProcess started = default;
        Marshal.ThrowExceptionForHR(corDebug.TryCreateProcess(program, Marshal.PtrToStringUni(commandLine)!, 0, 0, true, flags, environment, folder ?? Environment.CurrentDirectory,
            startup, (nint)(&started), CorDebugCreateProcessFlags.DEBUG_NO_SPECIAL_OPTIONS, out ICorDebugProcess process));
        held.Value = process;
        return started;
    };
}
