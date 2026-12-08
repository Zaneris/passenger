using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>What a helper of Passenger's (Roslyn's server, the project host, a language server) holds of the machine's
/// memory, and the most it may hold (<see cref="Bound"/>): one past it is ended by its owner and started again, said once,
/// rather than left to take the machine down. Watched on a timer of its own every <see cref="Every"/>, a look at a helper
/// within its bound making nothing. Any thread.</summary>
public static partial class HelperMemory
{
    /// <summary>The variable that gives <see cref="Bound"/> in megabytes, for a person whose machine needs another; a value
    /// there that is no whole number above 0 is fatal.</summary>
    [IdentifierHome]
    public const string BoundVariable = "PASSENGER_HELPER_MEMORY_MB";

    /// <summary>How often each helper watched is looked at.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    private static readonly Lock Gate = new();
    private static readonly List<Watched> Watching = [];
    private static Timer? timer;

    /// <summary>The most a helper may hold: half the memory the machine gives Passenger (its physical memory, or a
    /// container's limit), or what <see cref="BoundVariable"/> says. Roslyn's server holds about 2 GB in a solution of
    /// 70 projects, so half of any machine Passenger runs on is far past what a helper needs, and one past it leaves the
    /// rest of the machine less than the helper alone.</summary>
    public static long Bound
    {
        get
        {
            long read = Interlocked.Read(ref bound);
            if (read == 0)
            {
                read = EnvironmentValues.Count(BoundVariable) is int megabytes ? megabytes * 1024L * 1024 : GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
                Interlocked.Exchange(ref bound, read);
            }
            return read;
        }
    }

    /// <summary><see cref="Bound"/> once read; 0 before.</summary>
    private static long bound;

    /// <summary>Watches a helper's process: the first look that finds it holding more than <paramref name="bound"/> says
    /// (<see cref="Bound"/>, or a test's own for that helper alone) calls <paramref name="over"/> with what it held, on the
    /// timer's thread, once. Disposed, or the process gone, it is looked at no more.</summary>
    public static IDisposable Watch(Process process, Func<long> bound, Action<long> over)
    {
        Watched watched = new(process, bound, over);
        lock (Gate)
        {
            Watching.Add(watched);
            timer ??= new Timer(static _ => Look(), null, Every, Every);
        }
        return new Scope(() => Stop(watched));
    }

    /// <summary>What process <paramref name="id"/> holds now, in bytes: its own memory, in the machine's memory or put
    /// aside by the system (Linux's anonymous resident and swapped pages, macOS's physical footprint, Windows' private
    /// bytes, through <paramref name="handle"/> where given, else one opened for the look); null for one gone or
    /// unreadable. Allocates nothing on macOS and Linux, nor on Windows given a handle.</summary>
    public static unsafe long? Of(int id, SafeProcessHandle? handle = null)
    {
        if (OperatingSystem.IsWindows() && handle is null)
        {
            using SafeProcessHandle opened = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, inherit: false, (uint)id);
            return opened.IsInvalid ? null : Of(id, opened);
        }
        if (OperatingSystem.IsMacOS())
        {
            byte* usage = stackalloc byte[UsageSize];
            return ProcPidRusage(id, UsageFlavor, usage) == 0 ? (long)*(ulong*)(usage + FootprintOffset) : null;
        }
        if (OperatingSystem.IsLinux())
        {
            return LinuxHeld(id);
        }
        if (OperatingSystem.IsWindows() && handle is { IsInvalid: false, IsClosed: false })
        {
            MemoryCounters counters = new() { Size = (uint)sizeof(MemoryCounters) };
            return GetProcessMemoryInfo(handle, &counters, counters.Size) ? (long)counters.PrivateUsage : null;
        }
        return null;
    }

    private static void Stop(Watched watched)
    {
        lock (Gate)
        {
            Watching.Remove(watched);
        }
    }

    /// <summary>Each helper watched, looked at in turn; one past the bound told once and let go of.</summary>
    private static void Look()
    {
        Watched? past = null;
        long held = 0;
        lock (Gate)
        {
            for (int i = Watching.Count - 1; i >= 0; i--)
            {
                Watched each = Watching[i];
                if (!DotnetProcesses.Runs(each.Process))
                {
                    Watching.RemoveAt(i);
                    continue;
                }
                if (past is null && Held(each.Process) is long now && now > each.Bound())
                {
                    Watching.RemoveAt(i);
                    (past, held) = (each, now);
                }
            }
        }
        // Outside the lock: the owner ends the helper, which may watch another in its place.
        past?.Over(held);
    }

    /// <summary>What a process watched holds (<see cref="Of"/>); null for one that went as it was looked at, whose handle
    /// Windows no longer gives.</summary>
    private static long? Held(Process process)
    {
        try
        {
            return Of(process.Id, OperatingSystem.IsWindows() ? process.SafeHandle : null);
        }
        catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>RssAnon and VmSwap of <c>/proc/ID/status</c>, read into the stack.</summary>
    private static unsafe long? LinuxHeld(int id)
    {
        Span<byte> path = stackalloc byte[32];
        "/proc/"u8.CopyTo(path);
        if (!id.TryFormat(path[6..], out int digits, default, CultureInfo.InvariantCulture))
        {
            return null;
        }
        "/status\0"u8.CopyTo(path[(6 + digits)..]);
        int file;
        fixed (byte* named = path)
        {
            file = Libc.Open(named, Libc.ReadOnly | Libc.ClosedOnExec);
        }
        if (file < 0)
        {
            return null;
        }
        const int Longest = 4096;
        byte* text = stackalloc byte[Longest];
        nint read = Libc.Read(file, text, Longest);
        _ = Libc.Close(file);
        if (read <= 0)
        {
            return null;
        }
        return HeldOf(new ReadOnlySpan<byte>(text, (int)read));
    }

    /// <summary>What a Linux status says a process holds of its own, in bytes: its anonymous memory resident (RssAnon) and
    /// swapped out (VmSwap, none where swap is off); null where it says no RssAnon (a kernel before 4.5).</summary>
    internal static long? HeldOf(ReadOnlySpan<byte> status) =>
        Kilobytes(status, "RssAnon:"u8) is long resident ? (resident + (Kilobytes(status, "VmSwap:"u8) ?? 0)) * 1024 : null;

    /// <summary>A status line's value in kilobytes ("RssAnon:     1234 kB"), or null where it has none.</summary>
    private static long? Kilobytes(ReadOnlySpan<byte> status, ReadOnlySpan<byte> key)
    {
        int at = status.IndexOf(key);
        if (at < 0 || (at > 0 && status[at - 1] != (byte)'\n'))
        {
            return null;
        }
        ReadOnlySpan<byte> rest = status[(at + key.Length)..].TrimStart(" \t"u8);
        int end = rest.IndexOfAny(" \n"u8);
        return long.TryParse(end < 0 ? rest : rest[..end], NumberStyles.None, CultureInfo.InvariantCulture, out long kilobytes) ? kilobytes : null;
    }

    private sealed class Watched(Process process, Func<long> bound, Action<long> over)
    {
        public Process Process { get; } = process;

        public Func<long> Bound { get; } = bound;

        public void Over(long held) => over(held);
    }

    private sealed class Scope(Action end) : IDisposable
    {
        private int ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0)
            {
                end();
            }
        }
    }

    /// <summary>proc_pid_rusage's RUSAGE_INFO_V0, struct rusage_info_v0's size, and where ri_phys_footprint lies in it.</summary>
    private const int UsageFlavor = 0;
    private const int UsageSize = 96;
    private const int FootprintOffset = 72;

    [LibraryImport("libc", EntryPoint = "proc_pid_rusage")]
    private static unsafe partial int ProcPidRusage(int pid, int flavor, byte* buffer);

    /// <summary>PROCESS_MEMORY_COUNTERS_EX.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetProcessMemoryInfo(SafeProcessHandle process, MemoryCounters* counters, uint size);
}
