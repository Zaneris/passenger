using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>kernel32: the process and its threads, the modules it finds functions in, and memory.</summary>
[Answers]
internal static unsafe class KernelCalls
{
    /// <summary>The program itself as a module, and the libraries answered, one module for them all.</summary>
    private const nint Program = 0x400000, System = 0x500000;

    /// <summary>The handles that stand for whoever asks, and US English.</summary>
    private const nint ThisProcess = -1, ThisThread = -2;

    private const uint English = 0x0409;

    /// <summary>The most a name's number is (MAKEINTRESOURCE); any more is where its text is.</summary>
    private const nint MostNumber = 0xFFFF;

    public static uint GetCurrentThreadId() => (uint)Environment.CurrentManagedThreadId;

    public static uint GetCurrentProcessId() => (uint)Environment.ProcessId;

    public static nint GetCurrentProcess() => ThisProcess;

    public static nint GetCurrentThread() => ThisThread;

    /// <summary>A thread held by a handle of another's making, so it can be asked whether it runs.</summary>
    private sealed record HeldThread(Thread Thread);

    public static int DuplicateHandle(nint process, nint handle, nint to, nint* made, uint access, int inherit, uint options)
    {
        *made = handle == ThisThread ? Handles.Add(new HeldThread(Thread.CurrentThread)) : handle;
        return 1;
    }

    public static int GetExitCodeThread(nint thread, uint* code)
    {
        const uint StillActive = 259;
        Thread? held = thread == ThisThread ? Thread.CurrentThread : Handles.Of<HeldThread>(thread)?.Thread;
        *code = held?.IsAlive == true ? StillActive : 0;
        return held is null ? 0 : 1;
    }

    public static int CloseHandle(nint handle) => Handles.Remove(handle) ? 1 : 0;

    /// <summary>A failure is told by what a function answers alone: none leaves a number to ask for.</summary>
    [Same]
    public static uint GetLastError() => 0;

    private static nint ModuleOf(char* name) => Answers.Library(Path.GetFileName(new string(name).Replace('\\', '/'))) != 0 ? System : 0;

    public static nint GetModuleHandleW(char* name) => name == null ? Program : ModuleOf(name);

    public static nint LoadLibraryExW(char* name, nint file, uint flags) => ModuleOf(name);

    public static nint LoadLibraryW(char* name) => ModuleOf(name);

    public static int FreeLibrary(nint module) => module is Program or System ? 1 : 0;

    public static nint GetProcAddress(nint module, byte* name) => module != System || (nint)name <= MostNumber ? 0 : Answers.Address(Marshal.PtrToStringUTF8((nint)name)!);

    public static uint GetModuleFileNameW(nint module, char* into, uint most) => (uint)Strings.Put(Environment.ProcessPath ?? string.Empty, into, (int)most);

    public static uint GetTickCount() => Ticks.Now;

    public static uint GetThreadLocale() => English;

    public static uint GetSystemDefaultLCID() => English;

    /// <summary>The themed controls are the only ones here, so an activation context, which chooses them, changes nothing.</summary>
    [Same]
    public static nint CreateActCtxW(void* described) => Program;

    [Same]
    public static int ActivateActCtx(nint context, nint* cookie)
    {
        *cookie = 1;
        return 1;
    }

    public static int DeactivateActCtx(uint flags, nint cookie) => 1;

    public static int GetCurrentActCtx(nint* context)
    {
        *context = 0;
        return 1;
    }

    [Same]
    public static int SetConsoleCtrlHandler(nint handler, int add) => 1;

    public static void GetStartupInfoW(uint* into)
    {
        const int Size = 104;
        new Span<byte>(into, Size).Clear();
        *into = Size;
    }

    /// <summary>Memory by its handle (GMEM_): an address that does not move, so its handle is where it lies.</summary>
    public static nint GlobalAlloc(uint flags, nuint size)
    {
        const uint Zeroed = 0x40;
        return (nint)((flags & Zeroed) != 0 ? NativeMemory.AllocZeroed(size) : NativeMemory.Alloc(size));
    }

    public static nint GlobalFree(nint memory)
    {
        NativeMemory.Free((void*)memory);
        return 0;
    }

    public static nint GlobalLock(nint memory) => memory;

    public static int GlobalUnlock(nint memory) => 0;
}
