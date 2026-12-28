using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>Windows' calls that more than one place makes, each declared once (kernel32's, ntdll's beneath it and advapi32's), and
/// what a process says of itself through them. Those that set the last error say it through
/// <see cref="Marshal.GetLastPInvokeError"/>.</summary>
[SupportedOSPlatform("windows")]
public static partial class Kernel32
{
    /// <summary>OpenProcess's PROCESS_TERMINATE.</summary>
    public const uint ProcessTerminate = 0x0001;

    /// <summary>OpenProcess's PROCESS_QUERY_LIMITED_INFORMATION, which a process of another user allows unless it is protected.</summary>
    public const uint ProcessQueryLimitedInformation = 0x1000;

    /// <summary>OpenProcess's PROCESS_QUERY_INFORMATION and PROCESS_VM_READ, to read what a process has loaded.</summary>
    public const uint ProcessQueryInformation = 0x0400;
    public const uint ProcessVmRead = 0x0010;

    /// <summary>OpenProcess's SYNCHRONIZE, to wait for the process.</summary>
    public const uint Synchronize = 0x100000;

    /// <summary>OpenProcessToken's TOKEN_QUERY.</summary>
    public const uint TokenQuery = 0x0008;

    /// <summary>GetStdHandle's and SetStdHandle's STD_INPUT_HANDLE, STD_OUTPUT_HANDLE and STD_ERROR_HANDLE.</summary>
    public const int StdInputHandle = -10;
    public const int StdOutputHandle = -11;
    public const int StdErrorHandle = -12;

    /// <summary>SetHandleInformation's HANDLE_FLAG_INHERIT: a handle a program started inherits.</summary>
    public const uint Inherited = 1;

    /// <summary>DuplicateHandle's DUPLICATE_SAME_ACCESS.</summary>
    public const uint SameAccess = 2;

    /// <summary>NtQueryInformationProcess's ProcessBasicInformation.</summary>
    private const int ProcessBasicInformation = 0;

    /// <summary>NtQueryInformationProcess's ProcessCommandLineInformation.</summary>
    private const int ProcessCommandLineInformation = 60;

    /// <summary>ERROR_ACCESS_DENIED.</summary>
    public const int AccessDenied = 5;

    /// <summary>TH32CS_SNAPPROCESS.</summary>
    private const uint SnapProcesses = 0x2;

    /// <summary>Each process running, by its id and the id of the process that started it, as one snapshot of the system's.</summary>
    public static unsafe List<(int Child, int Parent)> Processes()
    {
        List<(int Child, int Parent)> listed = [];
        using SafeFileHandle snapshot = CreateToolhelp32Snapshot(SnapProcesses, 0);
        if (snapshot.IsInvalid)
        {
            return listed;
        }
        ProcessEntry entry = new() { Size = (uint)sizeof(ProcessEntry) };
        for (bool more = Process32First(snapshot, &entry); more; more = Process32Next(snapshot, &entry))
        {
            listed.Add(((int)entry.ProcessId, (int)entry.ParentProcessId));
        }
        return listed;
    }

    /// <summary>PROCESSENTRY32W.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityBase;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    /// <summary>The id a process names as its parent's, from PROCESS_BASIC_INFORMATION, six pointer-sized fields with that
    /// id last; null when Windows will not say.</summary>
    public static unsafe int? ParentOf(SafeProcessHandle process)
    {
        nint* information = stackalloc nint[6];
        uint returned = 0;
        return NtQueryInformationProcess(process, ProcessBasicInformation, (byte*)information, (uint)(6 * sizeof(nint)), &returned) == 0
            ? (int)information[5]
            : null;
    }

    /// <summary>Whether a debugger is attached to a process, a runtime's debugger as Windows' own; false when Windows will not say.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CheckRemoteDebuggerPresent(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] out bool debugged);

    /// <summary>What a drive (<c>Z:</c>) stands for as the object manager names it (QueryDosDevice), its volume asked nothing;
    /// null for no such drive.</summary>
    public static unsafe string? DosDevice(string drive)
    {
        char[] name = new char[1024];
        fixed (char* into = name)
        {
            // The names come one after another, each ended by a NUL, the first the one in force.
            return QueryDosDevice(drive, into, (uint)name.Length) == 0 ? null : new string(into);
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint QueryDosDevice(string drive, char* into, uint most);

    /// <summary>Whether the volume at a root (C:\, \\server\share\) keeps files' owners and access lists
    /// (GetVolumeInformation's FILE_PERSISTENT_ACLS), as NTFS and ReFS do and FAT and exFAT do not; null when Windows will
    /// not say.</summary>
    public static unsafe bool? KeepsSecurity(string root)
    {
        const uint PersistentAcls = 0x8;
        uint flags = 0;
        return GetVolumeInformation(root, null, 0, null, null, &flags, null, 0) ? (flags & PersistentAcls) != 0 : null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetVolumeInformation(string root, char* name, uint nameSize, uint* serial, uint* longestName, uint* flags,
        char* system, uint systemSize);

    /// <summary>When a process began, as a FILETIME; null when Windows will not say.</summary>
    public static long? BeganAt(SafeProcessHandle process) => GetProcessTimes(process, out long began, out _, out _, out _) ? began : null;

    /// <summary>When a process began, where it names <paramref name="parent"/>, which began at <paramref name="parentBegan"/>,
    /// as its parent and began no earlier: Windows keeps a gone parent's id, which a later process may be given. Null where
    /// it names another, began first, or Windows will not say.</summary>
    public static long? BeganUnder(SafeProcessHandle process, int parent, long parentBegan) =>
        ParentOf(process) == parent && BeganAt(process) is { } began && began >= parentBegan ? began : null;

    /// <summary>The processor a process runs as, natively or by emulation (x64's and x86's on Arm64, x86's on x64): the
    /// machine GetProcessInformation gives, which Windows 10 does not; there IsWow64Process2 names x86's, and every other
    /// process runs as the system's own. Null when Windows will not say.</summary>
    public static unsafe Architecture? ProcessorOf(SafeProcessHandle process)
    {
        const int ProcessMachineTypeInfo = 9;
        ProcessMachine information = default;
        return GetProcessInformation(process, ProcessMachineTypeInfo, &information, (uint)sizeof(ProcessMachine)) ? Processor(information.Machine)
            : IsWow64Process2(process, out ushort built, out ushort native) ? Processor(built == 0 ? native : built) : null;

        static Architecture? Processor(ushort machine) => machine switch
        {
            0x014C => Architecture.X86,
            0x8664 => Architecture.X64,
            0xAA64 => Architecture.Arm64,
            _ => null,
        };
    }

    /// <summary>PROCESS_MACHINE_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMachine
    {
        public ushort Machine;
        public ushort Reserved;
        public uint Attributes;
    }

    /// <summary>GetProcessMitigationPolicy's ProcessUserShadowStackPolicy, and in its flags EnableUserShadowStack.</summary>
    private const int UserShadowStackPolicy = 15;
    private const uint UserShadowStacksOn = 1;

    /// <summary>ERROR_INVALID_PARAMETER, which a Windows older than a policy answers.</summary>
    private const int InvalidParameter = 87;

    /// <summary>Whether a process runs with hardware shadow stacks (CET), under which Windows ends it where a thread of it goes on
    /// from a place its shadow stack doesn't hold; null where the process does not say.</summary>
    public static bool? HasShadowStacks(int id)
    {
        using SafeProcessHandle process = OpenProcess(ProcessQueryInformation, false, (uint)id);
        return process.IsInvalid ? null
            : GetProcessMitigationPolicy(process, UserShadowStackPolicy, out uint flags, sizeof(uint)) ? (flags & UserShadowStacksOn) != 0
            : Marshal.GetLastPInvokeError() == InvalidParameter ? false : null;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessMitigationPolicy(SafeProcessHandle process, int policy, out uint flags, nuint size);

    [LibraryImport("kernel32.dll", EntryPoint = "GetProcessInformation", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetProcessInformation(SafeProcessHandle process, int kind, ProcessMachine* information, uint size);

    /// <summary>A process's executable, as the system started it (QueryFullProcessImageName): known from the moment the
    /// process is made, before its loader has listed any module; null when it is gone or Windows will not say.</summary>
    public static string? ExecutableOf(int process)
    {
        using SafeProcessHandle opened = OpenProcess(ProcessQueryLimitedInformation, false, (uint)process);
        return opened.IsInvalid ? null : ExecutableOf(opened);
    }

    /// <inheritdoc cref="ExecutableOf(int)"/>
    public static unsafe string? ExecutableOf(SafeProcessHandle process)
    {
        char* buffer = stackalloc char[32768];
        uint length = 32768;
        return QueryFullProcessImageName(process, 0, buffer, &length) ? new string(buffer, 0, (int)length) : null;
    }

    /// <summary>Whether a process has other rights than this one, as a pipe made for its user alone tells them: what it makes
    /// belongs to another owner (an elevated process's to the administrators), or its token is kept from this process. False
    /// where Windows says neither, the process gone.</summary>
    public static bool HasOtherRights(SafeProcessHandle process)
    {
        if (!OpenProcessToken(process, TokenQuery, out SafeAccessTokenHandle token))
        {
            return Marshal.GetLastPInvokeError() == AccessDenied;
        }
        using (token)
        {
            using WindowsIdentity its = new(token.DangerousGetHandle());
            using WindowsIdentity own = WindowsIdentity.GetCurrent();
            return its.Owner != own.Owner;
        }
    }

    /// <summary>The command line as the program was given it (NtQueryInformationProcess, Windows 8.1 on): a UNICODE_STRING
    /// pointing into the buffer after it.</summary>
    public static unsafe string? CommandLineOf(SafeProcessHandle process)
    {
        uint needed = 0;
        _ = NtQueryInformationProcess(process, ProcessCommandLineInformation, null, 0, &needed);
        if (needed == 0)
        {
            return null;
        }
        byte[] buffer = new byte[needed];
        fixed (byte* into = buffer)
        {
            if (NtQueryInformationProcess(process, ProcessCommandLineInformation, into, needed, &needed) != 0)
            {
                return null;
            }
            ushort bytes = *(ushort*)into;
            char* text = *(char**)(into + IntPtr.Size);
            return text is null ? null : new string(text, 0, bytes / sizeof(char));
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* name, uint* size);

    [LibraryImport("kernel32.dll", EntryPoint = "IsWow64Process2", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWow64Process2(SafeProcessHandle process, out ushort processMachine, out ushort nativeMachine);

    [LibraryImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)]
    public static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);

    /// <summary>The exit code a process Passenger ends is given, as .NET's own kill gives it.</summary>
    public const int Killed = -1;

    [LibraryImport("kernel32.dll", EntryPoint = "TerminateProcess")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TerminateProcess(SafeProcessHandle process, int exitCode);

    [LibraryImport("kernel32.dll", EntryPoint = "WaitForSingleObject")]
    public static partial uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [LibraryImport("kernel32.dll", EntryPoint = "GetProcessTimes")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenProcessToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("ntdll.dll", EntryPoint = "NtQueryInformationProcess")]
    public static unsafe partial int NtQueryInformationProcess(SafeProcessHandle process, int kind, byte* information, uint length, uint* returned);

    /// <summary>Holds every thread of a process, each once more than it was held; 0 where it did.</summary>
    [LibraryImport("ntdll.dll", EntryPoint = "NtSuspendProcess")]
    public static partial int SuspendProcess(SafeProcessHandle process);

    /// <summary>Lets every thread of a process go once of the times it is held; 0 where it did.</summary>
    [LibraryImport("ntdll.dll", EntryPoint = "NtResumeProcess")]
    public static partial int ResumeProcess(SafeProcessHandle process);

    [LibraryImport("kernel32.dll", EntryPoint = "OpenThread", SetLastError = true)]
    public static partial nint OpenThread(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);

    /// <summary>Holds a thread once more than it was held, which times it answers; uint.MaxValue where it could not.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "SuspendThread", SetLastError = true)]
    public static partial uint SuspendThread(nint thread);

    [LibraryImport("kernel32.dll", EntryPoint = "ResumeThread", SetLastError = true)]
    public static partial uint ResumeThread(nint thread);

    [LibraryImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "GetStdHandle", SetLastError = true)]
    public static partial nint GetStdHandle(int which);

    [LibraryImport("kernel32.dll", EntryPoint = "SetStdHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetStdHandle(int which, nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "SetHandleInformation", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetHandleInformation(nint handle, uint mask, uint flags);

    /// <summary>A handle of this process's copied as another of its own, one a program started inherits or not; null where
    /// the system refused.</summary>
    public static nint? Duplicate(nint handle, bool inherited) =>
        DuplicateHandle(GetCurrentProcess(), handle, GetCurrentProcess(), out nint copy, 0, inherited, SameAccess) ? copy : null;

    [LibraryImport("kernel32.dll", EntryPoint = "GetCurrentProcess")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", EntryPoint = "DuplicateHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateHandle(nint sourceProcess, nint source, nint targetProcess, out nint target, uint access,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, void* information, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateToolhelp32Snapshot", SetLastError = true)]
    private static partial SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool Process32First(SafeFileHandle snapshot, ProcessEntry* entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool Process32Next(SafeFileHandle snapshot, ProcessEntry* entry);
}
