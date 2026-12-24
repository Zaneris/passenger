using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A program started on Windows on a desktop of its own, made for it, never switched to, and closed once it has
/// ended: what it shows draws where no one sees it and takes no focus or key of the person's. .NET's start names no desktop
/// (STARTUPINFO's lpDesktop), so the program is started here (<see cref="PipedStart"/>), suspended until its job holds it
/// (<see cref="Lifeline"/>).</summary>
[SupportedOSPlatform("windows")]
public static partial class OwnDesktop
{
    private const uint GenericAll = 0x10000000;
    private const uint Suspended = 0x4;
    private static int made;

    /// <summary>Starts a program as <paramref name="start"/> says on a desktop of its own, held in a job that ends it with
    /// Passenger; suspended until <see cref="PipedProcess.Resume"/> where asked. What CreateProcess refuses, this throws.</summary>
    public static PipedProcess Start(ProcessStartInfo start, bool suspended) => Start(start, Suspended, (commandLine, flags, environment, folder, startup) =>
        CreateProcessW(null, commandLine, 0, 0, true, flags, environment, folder, startup, out NativeProcess started) ? started
            : throw new Win32Exception(Marshal.GetLastPInvokeError()), started => Resuming(started, suspended));

    /// <summary>Starts a program as <paramref name="start"/> says on a desktop of its own by a call of the caller's
    /// (<see cref="PipedStart.Start"/>).</summary>
    [VerbatimWords("a system call's refusal starting an app on a desktop of its own, which only a Passenger nobody sees makes and its agent or log reads")]
    public static PipedProcess Start(ProcessStartInfo start, uint flags, PipedStart.Create create, Func<NativeProcess, Action> resumes)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"passenger-{Environment.ProcessId}-{Interlocked.Increment(ref made)}");
        nint desktop = CreateDesktopW(name, 0, 0, 0, GenericAll, 0);
        if (desktop == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"No desktop of its own could be made for {Path.GetFileName(start.FileName)}");
        }
        try
        {
            return PipedStart.Start(start, name, flags, create, started =>
            {
                CloseAtEnd(started.ProcessId, desktop);
                return resumes(started);
            });
        }
        catch
        {
            CloseDesktop(desktop);
            throw;
        }
    }

    /// <summary>What lets a program started suspended run: at once, its job holding it, unless it is to stay held.</summary>
    private static Action Resuming(NativeProcess started, bool suspended)
    {
        nint thread = started.Thread;
        Action resume = () =>
        {
            if (Interlocked.Exchange(ref thread, 0) is var held and not 0)
            {
                _ = Kernel32.ResumeThread(held);
                Kernel32.CloseHandle(held);
            }
        };
        using SafeProcessHandle process = new(started.Process, ownsHandle: true);
        if (!suspended)
        {
            Lifeline.HoldFamily(started.ProcessId, process);
            resume();
        }
        return resume;
    }

    /// <summary>Closes a program's desktop once the program has ended: closed before its first thread took it, the desktop
    /// would go under it.</summary>
    private static void CloseAtEnd(int process, nint desktop)
    {
        ProcessEnd ended = new(Kernel32.OpenProcess(Kernel32.Synchronize, false, (uint)process));
        _ = ThreadPool.RegisterWaitForSingleObject(ended, (_, _) =>
        {
            CloseDesktop(desktop);
            ended.Dispose();
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>The program's own process handle, signalled as it ends.</summary>
    private sealed class ProcessEnd : WaitHandle
    {
        public ProcessEnd(SafeProcessHandle process)
        {
            SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: true);
            process.SetHandleAsInvalid();
        }
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktopW(string name, nint device, nint mode, int flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseDesktop(nint desktop);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessW(string? application, nint commandLine, nint processSecurity, nint threadSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment, string? folder, nint startup, out NativeProcess started);
}
