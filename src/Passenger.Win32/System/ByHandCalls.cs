using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>Functions Windows Forms itself does without and programs call by hand, by how many of the study's do (#3595): clocks, memory, consoles, and what is said of
/// the machine and the person.</summary>
[Answers]
internal static unsafe class ByHandCalls
{
    public static int QueryPerformanceCounter(long* into)
    {
        *into = Stopwatch.GetTimestamp();
        return 1;
    }

    public static int QueryPerformanceFrequency(long* into)
    {
        *into = Stopwatch.Frequency;
        return 1;
    }

    public static ulong GetTickCount64() => (ulong)Ticks.Whole;

    public static uint timeGetTime() => Ticks.Now;

    /// <summary>The system's clock is as fine as it is, without being asked.</summary>
    public static uint timeBeginPeriod(uint milliseconds) => 0;

    public static uint timeEndPeriod(uint milliseconds) => 0;

    /// <summary>How fine and how coarse the system's clock can be: a millisecond, and Windows' own most.</summary>
    public static uint timeGetDevCaps(uint* told, uint size)
    {
        const uint Coarsest = 1_000_000, WrongRoom = 129;
        if (told == null || size < 2 * sizeof(uint))
        {
            return WrongRoom;
        }
        (told[0], told[1]) = (1, Coarsest);
        return 0;
    }

    /// <summary>Whether there is a network at all; how it goes out is not told.</summary>
    public static int InternetGetConnectedState(uint* how, uint none)
    {
        const uint ByNetwork = 2;
        bool isThere = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
        *how = isThere ? ByNetwork : 0;
        return isThere ? 1 : 0;
    }

    [Same]
    public static int EmptyWorkingSet(nint process) => 1;

    public static nint LocalAlloc(uint flags, nuint size) => KernelCalls.GlobalAlloc(flags, size);

    public static nint LocalFree(nint memory) => memory == 0 ? 0 : KernelCalls.GlobalFree(memory);

    public static void RtlMoveMemory(void* into, void* from, nuint size) => Buffer.MemoryCopy(from, into, size, size);

    public static void RtlZeroMemory(void* at, nuint size) => NativeMemory.Clear(at, size);

    public static int lstrlenW(char* text) => text == null ? 0 : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text).Length;

    /// <summary>A program built for this processor alone.</summary>
    public static int IsWow64Process(nint process, int* isOther)
    {
        *isOther = 0;
        return 1;
    }

    public static int IsDebuggerPresent() => Debugger.IsAttached ? 1 : 0;

    public static int GetUserNameW(char* into, uint* room)
    {
        string name = Environment.UserName;
        uint had = *room;
        *room = (uint)name.Length + 1;
        if (into == null || had <= name.Length)
        {
            return 0;
        }
        Strings.Put(name, into, (int)had);
        return 1;
    }

    /// <summary>What a root is: the app's own drive is a disk of the machine, and there is no other.</summary>
    public static uint GetDriveTypeW(char* root)
    {
        const uint NoRoot = 1, Fixed = 3;
        return root == null || Directory.Exists(Answers.PathAt(new string(root))) ? Fixed : NoRoot;
    }

    /// <summary>Its memory is the system's to share out, and it does.</summary>
    [Same]
    public static int SetProcessWorkingSetSize(nint process, nint least, nint most) => 1;

    [Same]
    public static int SetDllDirectoryW(char* folder) => 1;

    /// <summary>By what name the taskbar puts a program's windows together, which here is its own.</summary>
    [Same]
    public static int SetCurrentProcessExplicitAppUserModelID(char* name) => 0;

    /// <summary>No window of text is opened: what a program writes to its console goes to its standard output, which is there already.</summary>
    [Same]
    public static int AllocConsole() => 1;

    [Same]
    public static int FreeConsole() => 1;

    /// <summary>The console it was started from, where it was started from one.</summary>
    public static int AttachConsole(uint process) => Console.IsOutputRedirected ? 0 : 1;

    /// <summary>None, so there is none to hide or show either.</summary>
    public static nint GetConsoleWindow() => 0;
}
