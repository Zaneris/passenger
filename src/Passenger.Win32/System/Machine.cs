using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What is true of the machine now, asked of the system itself: macOS' kernel or Linux' /proc. What a system doesn't tell is null, and never made up.</summary>
internal static unsafe partial class Machine
{
    /// <summary>What memory there is, how much of it a program could have at once, what of it holds files, and the room on disk besides: how much, and in use.</summary>
    public readonly record struct Memory(long Total, long Available, long Files, long Swap, long SwapUsed);

    /// <summary>For how long a processor has done what since the machine began, in units of 100 nanoseconds.</summary>
    public readonly record struct Work(long User, long Kernel, long Idle)
    {
        public static Work operator +(Work one, Work other) => new(one.User + other.User, one.Kernel + other.Kernel, one.Idle + other.Idle);
    }

    /// <summary>The system counts its processors' work in hundredths of a second.</summary>
    private const long Tick = TimeSpan.TicksPerSecond / 100;

    public static Memory? MemoryNow()
    {
        if (OperatingSystem.IsMacOS())
        {
            const int Counts = 38, VirtualMemory = 4;
            // vm_statistics64: pages free, active, inactive and wired; then, after nine numbers of 64 bits, purgeable ones; and those that hold files.
            const int Inactive = 2, Purgeable = 22, OfFiles = 34;
            uint* pages = stackalloc uint[Counts];
            uint count = Counts;
            Span<ulong> swap = stackalloc ulong[4];
            if (AskedOf("hw.memsize") is not { } total || VirtualMemoryNow(HostSelf(), VirtualMemory, pages, &count) != 0 || !Fill("vm.swapusage", MemoryMarshal.AsBytes(swap)))
            {
                return null;
            }
            long page = Environment.SystemPageSize;
            return new Memory(total, ((long)pages[0] + pages[Inactive] + pages[Purgeable]) * page, pages[OfFiles] * page, (long)swap[0], (long)swap[2]);
        }
        Dictionary<string, long> told = File.ReadLines("/proc/meminfo").Select(line => line.Split(':', 2)).Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => Number(parts[1].AsSpan().Trim().ToString().Split(' ')[0]) * 1024, StringComparer.Ordinal);
        return told.TryGetValue("MemTotal", out long all) && told.TryGetValue("MemAvailable", out long available)
            ? new Memory(all, available, told.GetValueOrDefault("Cached"), told.GetValueOrDefault("SwapTotal"), told.GetValueOrDefault("SwapTotal") - told.GetValueOrDefault("SwapFree")) : null;
    }

    /// <summary>What each processor has done.</summary>
    public static IReadOnlyList<Work> Processors()
    {
        if (OperatingSystem.IsMacOS())
        {
            const int Loads = 2, States = 4;
            uint processors = 0, count = 0;
            uint* loads = null;
            if (ProcessorsNow(HostSelf(), Loads, &processors, &loads, &count) != 0)
            {
                return [];
            }
            Work[] told = new Work[processors];
            for (int i = 0; i < told.Length; i++)
            {
                // Of programs, of the kernel, idle, and of programs that give way to others.
                uint* one = loads + (i * States);
                told[i] = new Work(((long)one[0] + one[3]) * Tick, one[1] * Tick, one[2] * Tick);
            }
            _ = LetGo(*(uint*)NativeLibrary.GetExport(NativeLibrary.Load(Library), "mach_task_self_"), (nint)loads, (nint)count * sizeof(uint));
            return told;
        }
        return [.. File.ReadLines("/proc/stat").TakeWhile(line => line.StartsWith("cpu", StringComparison.Ordinal)).Skip(1).Select(line =>
        {
            // user nice system idle iowait irq softirq steal
            long[] parts = [.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(Number)];
            return new Work((parts[0] + parts[1]) * Tick, (parts[2] + parts[5] + parts[6] + parts[7]) * Tick, (parts[3] + parts[4]) * Tick);
        })];
    }

    /// <summary>The drive a folder is on, or is to be on where it isn't there yet.</summary>
    public static DriveInfo DriveOf(string folder)
    {
        string at = Path.GetFullPath(folder);
        while (!Directory.Exists(at) && Path.GetDirectoryName(at) is { } above)
        {
            at = above;
        }
        return new DriveInfo(at);
    }

    /// <summary>When the machine began.</summary>
    public static DateTime? Began()
    {
        if (OperatingSystem.IsMacOS())
        {
            Span<long> time = stackalloc long[2];
            return Fill("kern.boottime", MemoryMarshal.AsBytes(time)) ? DateTime.UnixEpoch.AddSeconds(time[0]) : null;
        }
        const string Mark = "btime ";
        return File.ReadLines("/proc/stat").FirstOrDefault(line => line.StartsWith(Mark, StringComparison.Ordinal)) is { } told ? DateTime.UnixEpoch.AddSeconds(Number(told[Mark.Length..])) : null;
    }

    /// <summary>How many threads all programs have.</summary>
    public static int? Threads()
    {
        if (OperatingSystem.IsMacOS())
        {
            const int Load = 4, Counts = 4, OfThreads = 3;
            uint set = 0, count = Counts;
            int* told = stackalloc int[Counts];
            return DefaultSet(HostSelf(), &set) == 0 && SetNow(set, Load, told, &count) == 0 ? told[OfThreads] : null;
        }
        // The fourth word: those running and all there are.
        return File.ReadAllText("/proc/loadavg").Split(' ') is [_, _, _, var threads, ..] && threads.Split('/') is [_, var all] ? (int)Number(all) : null;
    }

    /// <summary>How much memory a program has to itself, and the program that started it: 0 where the system doesn't tell this one.</summary>
    public static long OwnMemoryOf(int process)
    {
        if (OperatingSystem.IsMacOS())
        {
            // rusage_info_v0: an identity of 16 bytes and ten numbers, the eighth what the program costs the machine.
            long* told = stackalloc long[12];
            return UsedBy(process, 0, told) == 0 ? told[9] : 0;
        }
        return Words(process, "statm") is [_, var here, var shared, ..] ? (Number(here) - Number(shared)) * Environment.SystemPageSize : 0;
    }

    /// <summary>Where the file a program runs from is; null where the system doesn't tell this one.</summary>
    public static string? ProgramOf(int process)
    {
        if (OperatingSystem.IsMacOS())
        {
            const int Most = 4096;
            byte* into = stackalloc byte[Most];
            return PathOf(process, into, Most) > 0 ? Marshal.PtrToStringUTF8((nint)into) : null;
        }
        try
        {
            return new FileInfo($"/proc/{process.ToString(CultureInfo.InvariantCulture)}/exe").LinkTarget;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static int ParentOf(int process)
    {
        if (OperatingSystem.IsMacOS())
        {
            // proc_bsdinfo, whose fifth number it is.
            const int About = 3, Size = 136, OfParent = 4;
            uint* told = stackalloc uint[Size / sizeof(uint)];
            return ToldOf(process, About, 0, told, Size) == Size ? (int)told[OfParent] : 0;
        }
        // Behind the name, which may have any letters: its state, then its parent.
        return Words(process, "stat") is { Length: > 0 } words && Array.FindLastIndex(words, word => word.EndsWith(')')) is >= 0 and int name && words.Length > name + 2 ? (int)Number(words[name + 2]) : 0;
    }

    private static string[] Words(int process, string file)
    {
        try
        {
            return File.ReadAllText($"/proc/{process.ToString(CultureInfo.InvariantCulture)}/{file}").Split(' ');
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>What the processor's maker calls it; where the system has no words for it, as of most Arm ones on Linux, its maker's name and its kind, by the numbers it has for
    /// itself. There is always something, as on Windows.</summary>
    public static string ProcessorName()
    {
        if (OperatingSystem.IsMacOS())
        {
            Span<byte> into = stackalloc byte[256];
            return Fill("machdep.cpu.brand_string", into) ? System.Text.Encoding.UTF8.GetString(into[..into.IndexOf((byte)0)]) : Kind;
        }
        return WordIn("model name") ?? ArmProcessors.Name(NumberIn("CPU implementer"), NumberIn("CPU part")) ?? Kind;
    }

    /// <summary>What Linux says of the first processor by a word of its own.</summary>
    private static string? WordIn(string mark)
    {
        const string Told = "/proc/cpuinfo";
        return File.Exists(Told) && File.ReadLines(Told).FirstOrDefault(line => line.StartsWith(mark, StringComparison.Ordinal))?.Split(':', 2) is [_, var words] && words.Trim() is { Length: > 0 } word ? word : null;
    }

    private static int? NumberIn(string mark) => WordIn(mark) is { } told && told.StartsWith("0x", StringComparison.Ordinal) && int.TryParse(told[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>Who made the processor, as it says itself.</summary>
    public static string? ProcessorMaker() => OperatingSystem.IsMacOS() ? RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "Apple" : WordsOf("machdep.cpu.vendor") : WordIn("vendor_id") ?? ArmProcessors.Maker(NumberIn("CPU implementer"));

    /// <summary>The kind of processor, which is known of every one.</summary>
    private static string Kind => $"{RuntimeInformation.OSArchitecture} processor";

    private static long Number(string text) => long.Parse(text, CultureInfo.InvariantCulture);

    private static long? AskedOf(string name)
    {
        Span<long> told = stackalloc long[1];
        return Fill(name, MemoryMarshal.AsBytes(told)) ? told[0] : null;
    }

    /// <summary>Fills in what macOS' kernel tells by a name, the rest of it zero.</summary>
    private static bool Fill(string name, Span<byte> into)
    {
        into.Clear();
        nint length = into.Length;
        fixed (byte* told = into)
        {
            return KernelTells(name, told, &length, 0, 0) == 0;
        }
    }

    private const string Library = "libSystem.dylib";

    [DllImport(Library, EntryPoint = "sysctlbyname")]
    private static extern int KernelTells([MarshalAs(UnmanagedType.LPUTF8Str)] string name, void* into, nint* length, nint given, nint givenLength);

    [DllImport(Library, EntryPoint = "proc_pid_rusage")]
    private static extern int UsedBy(int process, int kind, void* into);

    [DllImport(Library, EntryPoint = "proc_pidpath")]
    private static extern int PathOf(int process, byte* into, uint room);

    [DllImport(Library, EntryPoint = "proc_pidinfo")]
    private static extern int ToldOf(int process, int which, ulong argument, void* into, int room);

    [DllImport(Library, EntryPoint = "mach_host_self")]
    private static extern uint HostSelf();

    [DllImport(Library, EntryPoint = "host_statistics64")]
    private static extern int VirtualMemoryNow(uint host, int which, uint* into, uint* count);

    [DllImport(Library, EntryPoint = "host_processor_info")]
    private static extern int ProcessorsNow(uint host, int which, uint* processors, uint** into, uint* count);

    [DllImport(Library, EntryPoint = "vm_deallocate")]
    private static extern int LetGo(uint task, nint address, nint size);

    [DllImport(Library, EntryPoint = "processor_set_default")]
    private static extern int DefaultSet(uint host, uint* set);

    [DllImport(Library, EntryPoint = "processor_set_statistics")]
    private static extern int SetNow(uint set, int which, int* into, uint* count);
}
