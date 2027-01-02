using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>On Windows, the console every child shares, its code pages UTF-8 for output and input alike, the encoding
/// Passenger writes a child's input in and reads its output in first (<see cref="ChildEncoding"/>): a .NET program writes
/// its redirected output and reads its input in its console's code page, which a console made for one child alone takes
/// from the system (437 on an English Windows). It is the process's own console where it has one, else one made for it
/// with no window, whose Ctrl+C or Ctrl+Break sent to all it holds the process passes over; its code pages are set again
/// before each start, so a code page one child set is never the next one's.</summary>
[SupportedOSPlatform("windows")]
public static unsafe partial class SharedConsole
{
    private const uint Utf8CodePage = 65001;

    /// <summary>CreateFile's GENERIC_READ and GENERIC_WRITE.</summary>
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;

    private const uint CtrlC = 0;
    private const uint CtrlBreak = 1;

    /// <summary>How long the holder of a console being made has to write its first words, the console then made.</summary>
    private static readonly TimeSpan MakeLimit = TimeSpan.FromSeconds(10);

    private static readonly Lock Gate = new();

    /// <summary>Whether the process has a console to share, once looked for and made where it had none.</summary>
    private static bool? attached;

    /// <summary>Whether a child started now shares the process's console, its code pages set to UTF-8 first; false where
    /// there is none and none could be made, the child then given one of its own in the system's code page.</summary>
    internal static bool Ready()
    {
        lock (Gate)
        {
            uint process;
            attached ??= GetConsoleProcessList(&process, 1) > 0 || Make();
            return attached.Value && InUtf8();
        }
    }

    /// <summary>The console this process is attached to set to write and read UTF-8, which a child sharing it takes; false
    /// where the process has none.</summary>
    public static bool InUtf8() => SetConsoleOutputCP(Utf8CodePage) && SetConsoleCP(Utf8CodePage);

    /// <summary>Sends Ctrl+Break to the console process group <paramref name="group"/> leads, a program started in one of its
    /// own that shares this process's console, with what it started there: no other process on the console hears it, and a
    /// group so made hears no Ctrl+C. False where that program is not on this console, its group gone among them.</summary>
    public static bool Break(int group) => Holds((uint)group) && GenerateConsoleCtrlEvent(CtrlBreak, (uint)group);

    /// <summary>Starts a program by <paramref name="start"/> on the console another process of this user's is on, given the
    /// console's input, output and error as handles it may inherit: this process leaves its own console for that one and
    /// that one again once the program is on it, passing over its Ctrl+C meanwhile, and makes itself another when it next
    /// needs one. Its standard handles stay as they were. What Windows refuses, this throws.</summary>
    [VerbatimWords("a system call's refusal reaching a terminal's console, which the debugger's failure quotes")]
    public static T On<T>(int process, Func<(nint In, nint Out, nint Error), T> start)
    {
        lock (Gate)
        {
            nint input = Kernel32.GetStdHandle(Kernel32.StdInputHandle);
            nint output = Kernel32.GetStdHandle(Kernel32.StdOutputHandle);
            nint error = Kernel32.GetStdHandle(Kernel32.StdErrorHandle);
            attached = null;
            _ = FreeConsole();
            try
            {
                if (!SetConsoleCtrlHandler(&PassOver, add: true) || !AttachConsole((uint)process))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "The terminal's console could not be joined");
                }
                using SafeFileHandle read = Opened("CONIN$");
                using SafeFileHandle write = Opened("CONOUT$");
                using SafeFileHandle errors = Opened("CONOUT$");
                return start((read.DangerousGetHandle(), write.DangerousGetHandle(), errors.DangerousGetHandle()));
            }
            finally
            {
                _ = FreeConsole();
                Kernel32.SetStdHandle(Kernel32.StdInputHandle, input);
                Kernel32.SetStdHandle(Kernel32.StdOutputHandle, output);
                Kernel32.SetStdHandle(Kernel32.StdErrorHandle, error);
            }
        }
    }

    /// <summary>The console's input or its screen, by the name Windows gives each, as a handle a program may inherit.</summary>
    private static SafeFileHandle Opened(string name)
    {
        SafeFileHandle opened = Kernel32.CreateFile(name, GenericRead | GenericWrite, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (opened.IsInvalid || !Kernel32.SetHandleInformation(opened.DangerousGetHandle(), Kernel32.Inherited, Kernel32.Inherited))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        return opened;
    }

    /// <summary>Whether a process is attached to this process's console.</summary>
    private static bool Holds(uint process)
    {
        uint[] attached = new uint[64];
        while (true)
        {
            uint count;
            fixed (uint* into = attached)
            {
                count = GetConsoleProcessList(into, (uint)attached.Length);
            }
            if (count <= attached.Length)
            {
                return attached.AsSpan(0, (int)count).Contains(process);
            }
            attached = new uint[count * 2];
        }
    }

    /// <summary>Attaches the process to a console with no window: a holder's (<c>cmd /c pause</c>, started with none), taken
    /// once it has written, then ended. The process's standard handles stay as they were. False where none could be made.</summary>
    private static bool Make()
    {
        nint input = Kernel32.GetStdHandle(Kernel32.StdInputHandle);
        nint output = Kernel32.GetStdHandle(Kernel32.StdOutputHandle);
        nint error = Kernel32.GetStdHandle(Kernel32.StdErrorHandle);
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "pause"])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        Lifeline.Prepare(start);
        using Process holder = new() { StartInfo = start };
        string? unmade = null;
        try
        {
            holder.Start();
            // Its words come once its console is there; a holder silent past the limit is ended, which ends the read.
            using (CancellationTokenSource limit = new(MakeLimit))
            using (limit.Token.Register(() => End(holder)))
            {
                unmade = ChildProcesses.OutputStream(holder).ReadByte() < 0 ? $"{start.FileName} wrote nothing within {Durations.Said(MakeLimit)}"
                    : !AttachConsole((uint)holder.Id) ? string.Create(CultureInfo.InvariantCulture, $"error {Marshal.GetLastPInvokeError()} attaching to its console")
                    : !SetConsoleCtrlHandler(&PassOver, add: true) ? string.Create(CultureInfo.InvariantCulture, $"error {Marshal.GetLastPInvokeError()} passing over its Ctrl+C")
                    : null;
            }
        }
        catch (Exception failed) when (failed is Win32Exception or IOException or InvalidOperationException)
        {
            unmade = failed.Message;
        }
        finally
        {
            End(holder);
            Kernel32.SetStdHandle(Kernel32.StdInputHandle, input);
            Kernel32.SetStdHandle(Kernel32.StdOutputHandle, output);
            Kernel32.SetStdHandle(Kernel32.StdErrorHandle, error);
        }
        if (unmade is not null)
        {
            PassengerLog.Write($"No console was made for the programs Passenger starts to share ({unmade}): each has one of its own, in the system's code page");
        }
        return unmade is null;
    }

    /// <summary>Ends the holder alone: the console it made lives on with the process attached to it.</summary>
    private static void End(Process holder)
    {
        try
        {
            holder.Kill();
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            // It had ended, or never started.
        }
    }

    /// <summary>A Ctrl+C or Ctrl+Break a child sends to the whole console, which would end the process, passed over.</summary>
    [UnmanagedCallersOnly]
    private static int PassOver(uint signal) => signal is CtrlC or CtrlBreak ? 1 : 0;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint GetConsoleProcessList(uint* processes, uint count);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GenerateConsoleCtrlEvent(uint signal, uint group);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleOutputCP(uint codePage);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleCP(uint codePage);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleCtrlHandler(delegate* unmanaged<uint, int> handler, [MarshalAs(UnmanagedType.Bool)] bool add);
}
