using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>kernel32: the process and its threads, the modules it finds functions in, and memory.</summary>
[Answers]
internal static unsafe partial class KernelCalls
{
    /// <summary>The program itself as a module, and the libraries answered, one module for them all.</summary>
    private const nint Program = 0x400000, System = 0x500000;

    /// <summary>The handles that stand for whoever asks, and US English.</summary>
    private const nint ThisProcess = -1, ThisThread = -2;

    private const uint English = 0x0409;

    /// <summary>The most a name's number is (MAKEINTRESOURCE); any more is where its text is.</summary>
    private const nint MostNumber = 0xFFFF;

    public static int GetComputerNameW(char* into, int* room)
    {
        string name = Environment.MachineName;
        if (into == null || *room <= name.Length)
        {
            *room = name.Length + 1;
            return 0;
        }
        *room = Strings.Put(name, into, *room);
        return 1;
    }

    /// <summary>MEMORYSTATUSEX: how much of the memory is in use in a hundred, what there is, with the room on disk too, and what a program may name.</summary>
    internal struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public long Total;
        public long Available;
        public long TotalWithDisk;
        public long AvailableWithDisk;
        public long TotalNamed;
        public long AvailableNamed;
        public long Extended;
    }

    public static int GlobalMemoryStatusEx(MemoryStatus* into)
    {
        const long Named = 0x7FFFFFFE0000;
        if (Machine.MemoryNow() is not { } now)
        {
            return 0;
        }
        *into = new MemoryStatus
        {
            Length = into->Length, Load = (uint)(100 * (now.Total - now.Available) / now.Total), Total = now.Total, Available = now.Available, TotalWithDisk = now.Total + now.Swap,
            AvailableWithDisk = now.Available + now.Swap - now.SwapUsed, TotalNamed = Named, AvailableNamed = Named - Environment.WorkingSet,
        };
        return 1;
    }

    /// <summary>The system's words for an error's number: none, so .NET names the number.</summary>
    [Same]
    public static uint FormatMessageW(uint flags, nint source, uint number, uint language, char* into, uint room, nint given) => 0;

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
    public static uint GetLastError() => (uint)LastError.Last;

    public static void SetLastError(uint number) => LastError.Is((int)number);

    private static nint ModuleOf(char* name) => Answers.Library(Path.GetFileName(new string(name).Replace('\\', '/'))) != 0 ? System : 0;

    public static nint GetModuleHandleW(char* name) => name == null ? Program : ModuleOf(name);

    public static nint LoadLibraryExW(char* name, nint file, uint flags) => ModuleOf(name);

    public static nint LoadLibraryW(char* name) => ModuleOf(name);

    public static int FreeLibrary(nint module) => module is Program or System ? 1 : 0;

    public static nint GetProcAddress(nint module, byte* name) => module != System || (nint)name <= MostNumber ? 0 : Answers.Address(Marshal.PtrToStringUTF8((nint)name)!);

    public static uint GetModuleFileNameW(nint module, char* into, uint most) => (uint)Strings.Put(Answers.ProgramPath() ?? string.Empty, into, (int)most);

    public static uint GetTickCount() => Ticks.Now;

    public static uint GetThreadLocale() => English;

    /// <summary>What a country has it as (LOCALE_): here in what it measures, "0" for meters and "1" for inches, for the person's own; how many letters that is.</summary>
    public static int GetLocaleInfoEx(char* name, uint what, char* into, int room)
    {
        const uint Measures = 0xD, WhatMask = 0xFFFF;
        const int WrongFlags = 1004, Needed = 2;
        if ((what & WhatMask) != Measures)
        {
            return LastError.Is(WrongFlags);
        }
        Strings.Put(global::System.Globalization.RegionInfo.CurrentRegion.IsMetric ? "0" : "1", into, room);
        return Needed;
    }

    public static uint GetSystemDefaultLCID() => English;

    /// <summary>The languages a thread wants the system's own words in: they are in the person's here, whatever a program wants.</summary>
    [Same]
    public static int SetThreadPreferredUILanguages(uint flags, char* languages, uint* count)
    {
        uint given = 0;
        for (char* at = languages; at != null && *at != '\0'; given++)
        {
            string name = new(at);
            if (!name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-'))
            {
                return 0;
            }
            at += name.Length + 1;
        }
        if (count != null && given > 0)
        {
            *count = given;
        }
        return 1;
    }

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

    /// <summary>Where each piece of memory a program asked for lies, by its handle (GMEM_): one that may move keeps its handle as it grows
    /// elsewhere, which Windows Forms relies on, and one that may not is its own.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, (nint At, nuint Size)> Pieces = new();

    public static nint GlobalAlloc(uint flags, nuint size)
    {
        const uint Moves = 0x2, Zeroed = 0x40;
        // A piece of no length that may move lies nowhere, so locking it gives nothing.
        nint at = (flags & Moves) != 0 && size == 0 ? 0 : (nint)((flags & Zeroed) != 0 ? NativeMemory.AllocZeroed(size) : NativeMemory.Alloc(size));
        nint handle = at;
        if ((flags & Moves) != 0)
        {
            // Its handle leads to it, by which Windows Forms reads some without locking them.
            handle = (nint)NativeMemory.Alloc((nuint)sizeof(nint));
            *(nint*)handle = at;
        }
        Pieces[handle] = (at, size);
        return handle;
    }

    /// <summary>How long a piece of memory is: of one .NET made for the program (Marshal.AllocHGlobal), as long as the system made it.</summary>
    public static nuint GlobalSize(nint memory) => Pieces.TryGetValue(memory, out (nint At, nuint Size) piece) ? piece.Size : memory == 0 ? 0 : OperatingSystem.IsMacOS() ? SizeOnMac(memory) : SizeOnLinux(memory);

    [LibraryImport("libc", EntryPoint = "malloc_size")]
    private static partial nuint SizeOnMac(nint memory);

    [LibraryImport("libc", EntryPoint = "malloc_usable_size")]
    private static partial nuint SizeOnLinux(nint memory);

    public static nint GlobalReAlloc(nint memory, nuint size, uint flags)
    {
        const uint Zeroed = 0x40;
        if (!Pieces.TryRemove(memory, out (nint At, nuint Size) before))
        {
            return 0;
        }
        nint at = (nint)NativeMemory.Realloc((void*)before.At, size), handle = memory == before.At ? at : memory;
        if (handle != at)
        {
            *(nint*)handle = at;
        }
        Pieces[handle] = (at, size);
        if ((flags & Zeroed) != 0 && size > before.Size)
        {
            NativeMemory.Clear((byte*)at + before.Size, size - before.Size);
        }
        return handle;
    }

    public static nint GlobalFree(nint memory)
    {
        if (Pieces.TryRemove(memory, out (nint At, nuint Size) piece) && piece.At != memory)
        {
            NativeMemory.Free((void*)piece.At);
        }
        NativeMemory.Free((void*)memory);
        return 0;
    }

    public static nint GlobalLock(nint memory) => Pieces.TryGetValue(memory, out (nint At, nuint Size) piece) ? piece.At : memory;

    public static int GlobalUnlock(nint memory) => 0;
}
