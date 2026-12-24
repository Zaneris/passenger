using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A program started on Windows by a call that is not .NET's own start, for what that one cannot ask: a desktop
/// (<see cref="OwnDesktop"/>), or a debugging interface that starts the program itself. Its standard streams are pipes of
/// its own that it alone inherits, whatever else is started beside it.</summary>
[SupportedOSPlatform("windows")]
public static partial class PipedStart
{
    private const int UseStandardHandles = 0x100;
    private const uint UnicodeEnvironment = 0x400;
    private const uint ExtendedStartupInfo = 0x80000;
    private const uint NoWindow = 0x08000000;
    private const uint NewProcessGroup = 0x200;
    private static readonly nint HandleList = 0x20002;

    /// <summary>The call that starts the program, given what CreateProcess takes: the command line, the creation flags, the
    /// environment's block, the folder (null for this process's) and STARTUPINFOEX's address; throws what refused it.</summary>
    public delegate NativeProcess Create(nint commandLine, uint flags, nint environment, string? folder, nint startup);

    /// <summary>Starts a program as <paramref name="start"/> says by <paramref name="create"/>, on <paramref name="desktop"/>
    /// where given, <paramref name="flags"/> being creation flags beside those the start itself asks;
    /// <paramref name="resumes"/> takes the handles it was given, for what lets it run (<see cref="PipedProcess.Resume"/>).</summary>
    public static PipedProcess Start(ProcessStartInfo start, string? desktop, uint flags, Create create, Func<NativeProcess, Action> resumes)
    {
        List<nint> theirs = [];
        List<nint> ours = [];
        try
        {
            (nint childIn, nint input) = Pipe(childReads: true, theirs, ours);
            (nint output, nint childOut) = Pipe(childReads: false, theirs, ours);
            (nint error, nint childErr) = Pipe(childReads: false, theirs, ours);
            NativeProcess started = On(start, desktop, flags, create, (childIn, childOut, childErr));
            return Taken(start, started, desktop, resumes, input, output, error);
        }
        catch
        {
            foreach (nint handle in ours)
            {
                Kernel32.CloseHandle(handle);
            }
            throw;
        }
        finally
        {
            foreach (nint handle in theirs)
            {
                Kernel32.CloseHandle(handle);
            }
        }
    }

    /// <summary>Starts a program as <paramref name="start"/> says by <paramref name="create"/> with the standard streams
    /// given, inheritable handles of this process's that are the caller's to close, and the only ones it inherits.</summary>
    [VerbatimWords("a system call's refusal starting a program, which its agent or log reads")]
    public static NativeProcess On(ProcessStartInfo start, string? desktop, uint flags, Create create, (nint In, nint Out, nint Error) streams)
    {
        nint[] inherited = [streams.In, streams.Out, streams.Error];
        nint desktopName = desktop is null ? 0 : Marshal.StringToHGlobalUni(desktop);
        nint commandLine = Marshal.StringToHGlobalUni(CommandLineOf(start));
        nint environment = Marshal.StringToHGlobalUni(EnvironmentOf(start));
        nint size = 0;
        _ = InitializeProcThreadAttributeList(0, 1, 0, ref size);
        nint attributes = Marshal.AllocHGlobal(size);
        nint handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
        bool listed = false;
        try
        {
            Marshal.Copy(inherited, 0, handles, inherited.Length);
            listed = InitializeProcThreadAttributeList(attributes, 1, 0, ref size);
            if (!listed || !UpdateProcThreadAttribute(attributes, 0, HandleList, handles, IntPtr.Size * inherited.Length, 0, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The handles a program inherits could not be named");
            }
            StartupInfoEx info = new()
            {
                StartupInfo = new StartupInfo
                {
                    Size = Marshal.SizeOf<StartupInfoEx>(),
                    Desktop = desktopName,
                    Flags = UseStandardHandles,
                    StandardInput = streams.In,
                    StandardOutput = streams.Out,
                    StandardError = streams.Error,
                },
                AttributeList = attributes,
            };
            uint asked = flags | UnicodeEnvironment | ExtendedStartupInfo | (start.CreateNoWindow ? NoWindow : 0) | (start.CreateNewProcessGroup ? NewProcessGroup : 0);
            string? folder = string.IsNullOrEmpty(start.WorkingDirectory) ? null : start.WorkingDirectory;
            unsafe
            {
                return create(commandLine, asked, environment, folder, (nint)(&info));
            }
        }
        finally
        {
            if (listed)
            {
                DeleteProcThreadAttributeList(attributes);
            }
            Marshal.FreeHGlobal(handles);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(environment);
            Marshal.FreeHGlobal(commandLine);
            Marshal.FreeHGlobal(desktopName);
        }
    }

    /// <summary>A program just started: held by its handle, as a child .NET starts is, so its id stays its own and its kill
    /// finds it after it has ended, before anything lets it run; and its streams.</summary>
    private static PipedProcess Taken(ProcessStartInfo start, NativeProcess started, string? desktop, Func<NativeProcess, Action> resumes, nint input, nint output, nint error)
    {
        Process process = Process.GetProcessById(started.ProcessId);
        _ = process.SafeHandle;
        Action resume = resumes(started);
        Encoding encoding = new UTF8Encoding(false);
        StreamWriter writer = new(new FileStream(new SafeFileHandle(input, ownsHandle: true), FileAccess.Write, 1), start.StandardInputEncoding ?? encoding) { AutoFlush = true };
        StreamReader? read = Reader(output, start.RedirectStandardOutput, start.StandardOutputEncoding ?? ChildEncoding.OfSystem);
        StreamReader? errors = Reader(error, start.RedirectStandardError, start.StandardErrorEncoding ?? ChildEncoding.OfSystem);
        return new PipedProcess(process, writer, read, errors, resume) { Desktop = desktop, ThreadId = started.ThreadId };
    }

    /// <summary>A stream the program writes, read: its reader where its start redirected it, else read to its end and dropped.</summary>
    private static StreamReader? Reader(nint handle, bool redirected, Encoding encoding)
    {
        FileStream stream = new(new SafeFileHandle(handle, ownsHandle: true), FileAccess.Read, 4096);
        if (redirected)
        {
            return new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false);
        }
        // Unheld: it lasts as long as the program, which no wait for the IDE to be quiet waits out.
        UnawaitedWork.Dismiss(BackgroundWork.Unheld(async () =>
        {
            await using (stream)
            {
                await stream.CopyToAsync(Stream.Null);
            }
        }));
        return null;
    }

    /// <summary>A pipe, its child's end inheritable and named in <paramref name="theirs"/>, its own end in
    /// <paramref name="ours"/>: (child's, ours) where the child reads, (ours, child's) where it writes.</summary>
    [VerbatimWords("a system call's refusal starting an app on a desktop of its own, which only a Passenger nobody sees makes and its agent or log reads")]
    private static (nint First, nint Second) Pipe(bool childReads, List<nint> theirs, List<nint> ours)
    {
        SecurityAttributes inherited = new() { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 1 };
        if (!CreatePipe(out nint read, out nint write, ref inherited, 0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "No pipe could be made for a program's stream");
        }
        (nint child, nint own) = childReads ? (read, write) : (write, read);
        _ = StandardHandles.NotInherited(own);
        theirs.Add(child);
        ours.Add(own);
        return childReads ? (child, own) : (own, child);
    }

    /// <summary>The program's command line, as Windows splits it back into its arguments.</summary>
    private static string CommandLineOf(ProcessStartInfo start) => start.ArgumentList.Count > 0 || string.IsNullOrEmpty(start.Arguments)
        ? WindowsCommandLine.Of([start.FileName, .. start.ArgumentList])
        : $"{WindowsCommandLine.Of([start.FileName])} {start.Arguments}";

    /// <summary>The program's environment as Windows takes a block of it: sorted by name, each variable ended by a NUL, the
    /// block by another.</summary>
    private static string EnvironmentOf(ProcessStartInfo start)
    {
        StringBuilder block = new();
        foreach ((string name, string? value) in start.Environment.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }
        return block.Append('\0').ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int Columns;
        public int Rows;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short ReservedSize;
        public nint ReservedBytes;
        public nint StandardInput;
        public nint StandardOutput;
        public nint StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public nint AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint Descriptor;
        public int InheritHandle;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(out nint read, out nint write, ref SecurityAttributes security, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateProcThreadAttribute(nint list, int flags, nint attribute, nint value, nint size, nint previous, nint returned);

    [LibraryImport("kernel32.dll")]
    private static partial void DeleteProcThreadAttributeList(nint list);
}

/// <summary>What starting a program answers (PROCESS_INFORMATION): the handles of its process and of its first thread, the
/// caller's to close, and their ids.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeProcess
{
    public nint Process;
    public nint Thread;
    public int ProcessId;
    public int ThreadId;
}

/// <summary>A program started by <see cref="PipedStart"/>: its process, its streams (null for one its
/// start did not redirect), and, for one started suspended, what lets it run.</summary>
public sealed class PipedProcess(Process process, StreamWriter input, StreamReader? output, StreamReader? error, Action resume)
{
    public Process Process { get; } = process;
    public StreamWriter Input { get; } = input;
    public StreamReader? Output { get; } = output;
    public StreamReader? Error { get; } = error;

    /// <summary>The name of the desktop it was started on, where that is one of its own.</summary>
    public string? Desktop { get; init; }

    /// <summary>The thread it was started on, which runs its Main.</summary>
    public int ThreadId { get; init; }

    /// <summary>Lets a program started suspended run its first instruction; nothing for one already running.</summary>
    public void Resume() => resume();
}
