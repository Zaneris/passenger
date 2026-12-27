using System.Buffers;
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A .NET program a debugger can attach to: its process, its executable's name, its command line, and the user it
/// runs as, <see cref="IsMine"/> when that is the person running Passenger.</summary>
public sealed record DotnetProcess(int Id, string Name, string CommandLine, string User, bool IsMine)
{
    /// <summary>The container it runs in, by name, or null for a program of this machine. Its <see cref="Id"/> is then the
    /// container's own, and 0 until Passenger's tools in the container have said which it is.</summary>
    public string? Container { get; init; }

    /// <summary>Started held with DOTNET_MODIFIABLE_ASSEMBLIES=debug, so a debugger attached to it may change its code
    /// (Hot Reload).</summary>
    public bool HotReload { get; init; }

    /// <summary>What a person should know before attaching (a Release build's code, a container's processor emulated), or null.</summary>
    public Words? Note { get; init; }

    /// <summary>Why no debugger can attach to it (its runtime's diagnostics turned off), or null when one can.</summary>
    public Words? WhyNot { get; init; }

    /// <summary>The executable's full path as the system gives it, or null where it gives none (a container's program,
    /// another user's).</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>What a person knows the program by where its host is known to name it otherwise than its executable does (a
    /// Unity editor by its project), or null.</summary>
    public string? Known { get; init; }

    /// <summary>The version of .NET Framework's runtime it runs (<see cref="FrameworkRuntimes.In"/>); null for a .NET program.</summary>
    public string? FrameworkVersion { get; init; }

    /// <summary>The runtime configuration the program was started on, read from its file as that stands now; null where its
    /// command line names its assembly by no full path, or it has none.</summary>
    public RuntimeConfig? Configured() => Assembly is { } own && Path.IsPathFullyQualified(own) ? RuntimeConfig.OfRun(own, IsHosted ? CommandWords : []) : null;

    /// <summary>What the program is to a person: what it is <see cref="Known"/> by, the .dll the dotnet host runs ("Shop.Api"
    /// for "dotnet Shop.Api.dll"), else the executable's name without its extension.</summary>
    public string Program => Known ?? (IsHosted && Assembly is { } dll ? Named(dll) : Executable);

    /// <summary>The program's own assembly as its command line names it, a path or a name in its working folder: the .dll
    /// the dotnet host or Passenger's helper host (<see cref="ChildProcesses.HelperHost"/>) runs, the one the helper host
    /// runs where the dotnet host runs it, else the .dll beside its apphost; null where the host runs a command of the
    /// SDK's (<c>dotnet run -e DOTNET_STARTUP_HOOKS=….dll</c>, as dotnet watch starts a program).</summary>
    public string? Assembly
    {
        get
        {
            List<string> words = Words(CommandLine);
            if (!IsHosted)
            {
                return words.Count == 0 ? null : (words[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? words[0][..^4] : words[0]) + ".dll";
            }
            int ran = Ran(words, 1);
            return ran < 0 ? null : Named(words[ran]) == ChildProcesses.HelperHost && Ran(words, ran + 1) is >= 0 and int helped ? words[helped] : words[ran];
        }
    }

    /// <summary>The options the dotnet host takes before the program it runs, each with a value after it.</summary>
    private static readonly string[] HostOptions = ["--additionalprobingpath", "--additional-deps", "--depsfile", "--fx-version", "--roll-forward",
        "--roll-forward-on-no-candidate-fx", "--runtimeconfig"];

    /// <summary>Where the .dll is that a host's words from <paramref name="at"/> run, past <c>exec</c> and the host's own
    /// options, as the dotnet host reads them; -1 where the first word left is no .dll, a command of the SDK's.</summary>
    private static int Ran(List<string> words, int at)
    {
        int word = at < words.Count && words[at] == "exec" ? at + 1 : at;
        while (word < words.Count && words[word].StartsWith('-'))
        {
            word += HostOptions.Contains(words[word], StringComparer.OrdinalIgnoreCase) ? 2 : 1;
        }
        return word < words.Count && words[word].EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? word : -1;
    }

    /// <summary>The command line's words, the program first, each as it was given.</summary>
    public IReadOnlyList<string> CommandWords => Words(CommandLine);

    /// <summary>The name without Windows' .exe; any other dot is the name's own ("Passenger.Tests").</summary>
    private string Executable => Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Name[..^4] : Name;

    /// <summary>Whether the dotnet host or Passenger's helper host runs it, the program's .dll among its arguments.</summary>
    private bool IsHosted => Executable.Equals("dotnet", StringComparison.OrdinalIgnoreCase) || Executable.Equals(ChildProcesses.HelperHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>A .dll's name without its folder (of any system's) or its extension.</summary>
    private static string Named(string dll) => dll[(dll.LastIndexOfAny(['/', '\\']) + 1)..^4];

    /// <summary>Whether a search typed into Attach to Process finds it: in its name, what it is known by, its process id, its
    /// user, its command line or its container's name.</summary>
    public bool Matches(string search) => search.Length == 0
        || Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || Known?.Contains(search, StringComparison.OrdinalIgnoreCase) == true
        || Container?.Contains(search, StringComparison.OrdinalIgnoreCase) == true
        || Id.ToString(CultureInfo.InvariantCulture).Contains(search, StringComparison.Ordinal)
        || User.Contains(search, StringComparison.OrdinalIgnoreCase)
        || CommandLine.Contains(search, StringComparison.OrdinalIgnoreCase);

    /// <summary>A command line's words as one is joined (<see cref="ChildProcesses.Quote"/>, or Windows' own): apart by
    /// white space, a stretch in double quotes held in its word, a quote escaped by a backslash.</summary>
    internal static List<string> Words(string commandLine)
    {
        List<string> words = [];
        StringBuilder word = new();
        bool quoted = false;
        bool any = false;
        for (int i = 0; i < commandLine.Length; i++)
        {
            char c = commandLine[i];
            if (c == '\\' && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
            {
                word.Append('"');
                any = true;
                i++;
            }
            else if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    any = false;
                }
            }
            else
            {
                word.Append(c);
                any = true;
            }
        }
        if (any)
        {
            words.Add(word.ToString());
        }
        return words;
    }
}

/// <summary>The .NET programs on this machine a debugger can attach to: CoreCLR's, found by what their runtime
/// opens for a debugger (.NET Framework and Mono open neither; <see cref="OnNetFramework"/> finds the first's). On macOS and Linux that is its debugger transport's pipes
/// in the user's temporary folder, named for the process and the time it started, so a crashed program's are told from a
/// process given its number since; on Windows its diagnostic port's named pipe. Passenger's own process is left out,
/// since no process debugs itself.</summary>
public static partial class DotnetProcesses
{
    /// <summary>A diagnostic port's pipe on Windows.</summary>
    [GeneratedRegex(@"^dotnet-diagnostic-(?<id>\d+)$")]
    private static partial Regex DiagnosticPort();

    /// <summary>Every .NET program a debugger can attach to now, by name then process id. Slow enough to be read off the UI
    /// thread: each process's command line and user is a call into the system.</summary>
    public static IReadOnlyList<DotnetProcess> List()
    {
        List<DotnetProcess> found = [];
        foreach ((int id, long? started) in Candidates())
        {
            if (id != Environment.ProcessId && Read(id, started) is { } process)
            {
                found.Add(process);
            }
        }
        return [.. found.DistinctBy(p => p.Id).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id)];
    }

    /// <summary>Every .NET Framework program a debugger can attach to now, as <see cref="List"/> gives .NET's: each process
    /// that runs a runtime of its (<see cref="FrameworkRuntimes.In"/>), but this one and those Windows does not let be read
    /// (another user's, an elevated one's), of which IIS's are listed all the same, saying why none attaches
    /// (<see cref="WhyKept"/>). None off Windows.</summary>
    public static IReadOnlyList<DotnetProcess> OnNetFramework()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }
        List<DotnetProcess> found = [];
        foreach (System.Diagnostics.Process each in System.Diagnostics.Process.GetProcesses())
        {
            using (each)
            {
                int id = each.Id;
                if (id == Environment.ProcessId)
                {
                    continue;
                }
                if (FrameworkRuntimes.In(each) is { } version && Read(id, null) is { } program)
                {
                    found.Add(program with { FrameworkVersion = version });
                }
                else if (each.ProcessName.Equals(IisWorker, StringComparison.OrdinalIgnoreCase) && WhyKept(id) is { } kept)
                {
                    found.Add(new DotnetProcess(id, IisWorker + ".exe", string.Empty, string.Empty, false) { WhyNot = kept });
                }
            }
        }
        return [.. found.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id)];
    }

    /// <summary>The process IIS runs a site in, as an account of the site's own.</summary>
    private const string IisWorker = "w3wp";

    /// <summary>Why Windows keeps a process that runs from this one, where it does: it runs as another account, or with an
    /// administrator's rights. Null where this one may read it, it has gone, and off Windows.</summary>
    public static Words? WhyKept(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryInformation | Kernel32.ProcessVmRead, false, (uint)id);
        return process.IsInvalid && Marshal.GetLastPInvokeError() == Kernel32.AccessDenied ? NeedsAdministrator : null;
    }

    /// <summary>Whether a debugger, Passenger's or another's, holds a process now. A runtime takes one at a time: a second one's
    /// attempt fails, and on macOS and Linux takes the runtime's pipes away with it, from the first debugger and from any later one.</summary>
    public static bool IsDebugged(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return RuntimeFiles.Of(id)?.Debugged == true;
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryInformation, false, (uint)id);
        return !process.IsInvalid && Kernel32.CheckRemoteDebuggerPresent(process, out bool debugged) && debugged;
    }

    /// <summary>The program with this process id, when it is one a debugger can attach to.</summary>
    public static DotnetProcess? Find(int id) => List().FirstOrDefault(p => p.Id == id);

    /// <summary>A process as the system describes it (name, command line, user), whether or not a debugger can attach to it;
    /// null when it has gone or cannot be read.</summary>
    public static DotnetProcess? Describe(int id) => Read(id, null);

    /// <summary>Whether a process with this id runs, any program's: one this user may not open (another user's, an elevated
    /// one) runs too.</summary>
    public static bool Runs(int id)
    {
        if (OperatingSystem.IsWindows())
        {
            // .NET's HasExited takes a process Windows will not open for one that has ended.
            using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation | Kernel32.Synchronize, false, (uint)id);
            return process.IsInvalid ? Marshal.GetLastPInvokeError() == Kernel32.AccessDenied : Kernel32.WaitForSingleObject(process, 0) == WaitTimeout;
        }
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
            return !process.HasExited && !Zombie(id);
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Whether a process Passenger holds runs: one it started by .NET's hold on it, which hears of its end however
    /// soon another process takes its id, so once this says it has ended its exit code reads; one it found as
    /// <see cref="Runs(int)"/> finds it, a zombie ended. A process it never started or has let go of is not running.</summary>
    public static bool Runs(System.Diagnostics.Process process)
    {
        try
        {
            return !process.HasExited && (OperatingSystem.IsWindows() || !Zombie(process.Id) || Started(process));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Windows opens another user's process, or an elevated one, for no question of .NET's.
            return Runs(process.Id);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>When a process started, in UTC, as the system recorded it; null when it has gone or cannot be read (another
    /// user's, an elevated one).</summary>
    public static DateTime? StartedAt(int id)
    {
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception unread) when (unread is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The start the runtime names a process's socket and pipes for (<see cref="RuntimeFiles"/>): on macOS the second
    /// it started, on Linux its start in clock ticks since boot; null for one gone, a zombie or unreadable, and on Windows.</summary>
    internal static unsafe long? StartKey(int id)
    {
        if (OperatingSystem.IsMacOS())
        {
            byte* info = stackalloc byte[BsdInfoSize];
            return ProcPidInfo(id, ProcPidTbsdInfo, 0, info, BsdInfoSize) == BsdInfoSize ? *(long*)(info + BsdStartOffset) : null;
        }
        return ProcStat.Of(id) is { State: not 'Z' } stat ? stat.Started : null;
    }

    /// <summary>The program image a process runs now, as a number each exec makes anew, by which what was read of its
    /// environment is known to be of the program it runs still: on macOS its pid version, on Linux where its environment
    /// begins in its memory. Null where it cannot be told (gone, another user's, partway through an exec on Linux) and on
    /// Windows. Asked of each process followed at every look, so nothing is made for it.</summary>
    internal static unsafe long? ImageOf(int id)
    {
        if (OperatingSystem.IsMacOS())
        {
            byte* info = stackalloc byte[UniqueInfoSize];
            return ProcPidInfo(id, ProcPidUniqueIdentifierInfo, 0, info, UniqueInfoSize) == UniqueInfoSize ? *(int*)(info + PidVersionOffset) : null;
        }
        return ProcStat.Of(id) is { Environment: > 0 } stat ? stat.Environment : null;
    }

    /// <summary>proc_pidinfo's unique identifiers of a process (PROC_PIDUNIQIDENTIFIERINFO), and its pid version among them
    /// (p_idversion), which an exec changes.</summary>
    private const int ProcPidUniqueIdentifierInfo = 17;
    private const int UniqueInfoSize = 56;
    private const int PidVersionOffset = 32;

    /// <summary>The folder a .NET program's runtime keeps its files in where its environment names none.</summary>
    internal const string RuntimeTemporary = "/tmp/";

    /// <summary>The temporary folder process <paramref name="id"/>'s runtime keeps its files in (<see cref="RuntimeFiles"/>), as
    /// the image it runs now names it, its TMPDIR, else <see cref="RuntimeTemporary"/>, with that image; null where its
    /// environment cannot be read (<see cref="FromImage"/>).</summary>
    internal static (long Image, string Folder)? TemporaryFolderOf(int id) =>
        FromImage(id, static entries => ValueIn(entries, "TMPDIR") is { Length: > 0 } own ? own : RuntimeTemporary);

    /// <summary>What a process's environment gives <see cref="FromImage"/>.</summary>
    private delegate T FromEnvironment<T>(ReadOnlySpan<byte> entries);

    /// <summary>What <paramref name="read"/> takes from a process's environment, with the image it was read of
    /// (<see cref="ImageOf"/>): none where the image cannot be told, or changed as it was read, or the environment cannot be
    /// read or holds no variable at all, as macOS gives a restricted program's (a system program's, as a wrapper's) and Linux
    /// one's partway through an exec. Read in a buffer rented, no string made but what <paramref name="read"/> makes.</summary>
    private static (long Image, T Read)? FromImage<T>(int id, FromEnvironment<T> read)
    {
        if (ImageOf(id) is not long image || RentedEnvironment(id, out Range entries) is not { } buffer)
        {
            return null;
        }
        try
        {
            ReadOnlySpan<byte> environment = buffer.AsSpan()[entries];
            if (environment.IsEmpty || environment[0] == 0)
            {
                return null;
            }
            T taken = read(environment);
            return ImageOf(id) == image ? (image, taken) : null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The processes of process group <paramref name="group"/> now, on macOS and Linux; none elsewhere.</summary>
    internal static IReadOnlyList<int> InGroup(int group)
    {
        HashSet<int> found = [];
        InGroups([group], found);
        return [.. found];
    }

    /// <summary>Adds the processes of each of <paramref name="groups"/> now to <paramref name="found"/>, on macOS and Linux;
    /// none elsewhere. Asked again and again (<see cref="Lifeline"/>'s look each second), so nothing is made for it: macOS
    /// lists a group's processes onto the stack; Linux keeps no list of them, so there each process /proc lists is asked
    /// its group, once for all the groups, a call that reads no file.</summary>
    internal static void InGroups(ReadOnlySpan<int> groups, HashSet<int> found)
    {
        if (OperatingSystem.IsMacOS())
        {
            Span<int> room = stackalloc int[256];
            foreach (int group in groups)
            {
                GroupInto(group, room, found);
            }
            return;
        }
        if (!OperatingSystem.IsLinux() || groups.IsEmpty)
        {
            return;
        }
        foreach (int id in Processes)
        {
            if (id > 0 && groups.Contains(GroupOf(id)))
            {
                found.Add(id);
            }
        }
    }

    /// <summary>A macOS group's processes, listed into <paramref name="room"/> and added to <paramref name="found"/>; a group
    /// that fills it is listed again into room four times as large.</summary>
    private static unsafe void GroupInto(int group, Span<int> room, HashSet<int> found)
    {
        const int GroupOnly = 2;
        int bytes;
        fixed (int* buffer = room)
        {
            bytes = ProcListPids(GroupOnly, (uint)group, buffer, room.Length * sizeof(int));
        }
        if (bytes >= room.Length * sizeof(int) && room.Length < 64 * 1024)
        {
            GroupInto(group, new int[room.Length * 4], found);
            return;
        }
        foreach (int id in room[..Math.Clamp(bytes / sizeof(int), 0, room.Length)])
        {
            if (id > 0)
            {
                found.Add(id);
            }
        }
    }

    /// <summary>The id of each process /proc lists, read from each folder's name where it lies; 0 for every other name.</summary>
    private static FileSystemEnumerable<int> Processes => new("/proc",
        static (ref FileSystemEntry entry) => int.TryParse(entry.FileName, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : 0,
        new EnumerationOptions { AttributesToSkip = 0 });

    /// <summary>A variable of the environment a process started with, as the system keeps it (KERN_PROCARGS2 on macOS, /proc
    /// on Linux), which it gives for a process of the same user; null where the process has none, or it cannot be read (gone,
    /// another user's, a program of the system's own, Windows). Asked of each process Passenger's groups hold, so no string
    /// is made but the value's.</summary>
    public static string? VariableOf(int id, string name)
    {
        if (RentedEnvironment(id, out Range entries) is not { } buffer)
        {
            return null;
        }
        try
        {
            return ValueIn(buffer.AsSpan()[entries], name);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The value of the first variable named <paramref name="name"/> among <paramref name="entries"/>, an
    /// environment's variables each ending with a NUL (up to an empty one); null where none is.</summary>
    internal static string? ValueIn(ReadOnlySpan<byte> entries, string name)
    {
        int most = Encoding.UTF8.GetMaxByteCount(name.Length) + 1;
        Span<byte> prefix = most <= 256 ? stackalloc byte[most] : new byte[most];
        int length = Encoding.UTF8.GetBytes(name, prefix);
        prefix[length++] = (byte)'=';
        while (!entries.IsEmpty)
        {
            int end = entries.IndexOf((byte)0);
            ReadOnlySpan<byte> entry = end < 0 ? entries : entries[..end];
            if (entry.IsEmpty)
            {
                break;
            }
            if (entry.StartsWith(prefix[..length]))
            {
                return Encoding.UTF8.GetString(entry[length..]);
            }
            entries = end < 0 ? default : entries[(end + 1)..];
        }
        return null;
    }

    /// <summary>The environment a process started with, its variables each ending with a NUL, at <paramref name="entries"/>
    /// in a buffer rented from the shared pool and sized to the system's record of it, which the caller gives back: null
    /// where it cannot be read (gone, another user's, Windows).</summary>
    private static byte[]? RentedEnvironment(int id, out Range entries)
    {
        entries = default;
        if (OperatingSystem.IsMacOS())
        {
            if (MacStartedRented(id, out int size) is not { } record)
            {
                return null;
            }
            entries = (size - EnvironmentIn(record.AsSpan(0, size)).Length)..size;
            return record;
        }
        if (!OperatingSystem.IsLinux() || LinuxEnvironmentRented(id, out int length) is not { } environment)
        {
            return null;
        }
        entries = ..length;
        return environment;
    }

    /// <summary>Whether this <see cref="System.Diagnostics.Process"/> started its process: a zombie of its own is .NET's to
    /// take, which it is about to, where a process found by its id has no start to give.</summary>
    private static bool Started(System.Diagnostics.Process process)
    {
        try
        {
            return process.StartInfo is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Whether a process has ended and waits for its parent to take its exit: one of another's, which .NET still finds
    /// running then.</summary>
    private static unsafe bool Zombie(int id)
    {
        if (OperatingSystem.IsMacOS())
        {
            // The short BSD side is given for another user's process too, and none (ESRCH) for a zombie, whose task is gone.
            byte* info = stackalloc byte[ShortBsdInfoSize];
            return ProcPidInfo(id, ProcPidtShortBsdInfo, 0, info, ShortBsdInfoSize) == ShortBsdInfoSize
                ? *(uint*)(info + ShortBsdStatusOffset) == ZombieStatus
                : Marshal.GetLastPInvokeError() == NoSuchProcess;
        }
        return ProcStat.Of(id) is { State: 'Z' };
    }

    /// <summary>Why a process's memory (a dump, a heap's snapshot) is read only through its own runtime: on Windows, it runs
    /// as a 32-bit program (<see cref="Runs32Bit"/>), whose runtime's reader a 64-bit Passenger cannot load; on macOS, no
    /// other program may read it, even a program of its own user's, its executable signed with the hardened runtime and
    /// without the get-task-allow entitlement, as an app notarized for release is (Godot's own builds among them). Null
    /// where it may be read or it cannot be asked.</summary>
    public static unsafe Words? WhyUnreadable(int id)
    {
        if (OperatingSystem.IsWindows())
        {
            return Runs32Bit(id) ? Unreadable32Bit(id.ToString(CultureInfo.InvariantCulture)) : null;
        }
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }
        uint flags = 0;
        if (CodeSigning(id, CodeSigningStatus, &flags, sizeof(uint)) != 0 || (flags & HardenedRuntime) == 0 || (flags & GetTaskAllow) != 0)
        {
            return null;
        }
        string? executable = Libc.ExecutableOf(id);
        // An app's executable is its bundle's, which is what is signed.
        Words named = executable is null ? ProcessNumbered(id.ToString(CultureInfo.InvariantCulture)) : PathNames.Shown(MacBundles.Of(executable) ?? executable, null);
        return UnreadableHardened(named);
    }

    /// <summary>csops' question of a process's code signing flags (CS_OPS_STATUS), and the flags of the hardened runtime
    /// (CS_RUNTIME) and of get-task-allow (CS_GET_TASK_ALLOW).</summary>
    private const uint CodeSigningStatus = 0;
    private const uint HardenedRuntime = 0x10000;
    private const uint GetTaskAllow = 0x4;

    [LibraryImport("libc", EntryPoint = "csops")]
    private static unsafe partial int CodeSigning(int pid, uint operation, void* answer, nuint size);

    /// <summary>The folder of the CoreCLR a process runs on (its libcoreclr or coreclr.dll, where the runtime's own tools lie
    /// beside it), read from the modules it has mapped; null when it has gone, is not readable, or maps none (a single-file
    /// app's runtime is inside its executable).</summary>
    public static string? RuntimeFolder(int id)
    {
        try
        {
            string? runtime = OperatingSystem.IsWindows() ? RuntimeWindows(id)
                : OperatingSystem.IsMacOS() ? RuntimeMac(id)
                : RuntimeLinux(id);
            return Path.GetDirectoryName(runtime);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
            or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static string? RuntimeLinux(int id)
    {
        foreach (string line in File.ReadLines(string.Create(CultureInfo.InvariantCulture, $"/proc/{id}/maps")))
        {
            // A mapped file's path is the line's last field and its only slashes.
            if (line.EndsWith("/libcoreclr.so", StringComparison.Ordinal))
            {
                return line[line.IndexOf('/', StringComparison.Ordinal)..];
            }
        }
        return null;
    }

    private static string? RuntimeWindows(int id)
    {
        using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
        foreach (System.Diagnostics.ProcessModule module in process.Modules)
        {
            if (module.FileName.EndsWith(@"\coreclr.dll", StringComparison.OrdinalIgnoreCase))
            {
                return module.FileName;
            }
        }
        return null;
    }

    /// <summary>Writes a minidump of a Windows process's heap to <paramref name="path"/> as the runtime's createdump.exe
    /// writes one (with its private memory, where the GC heap is), through the system's dbghelp, which holds the
    /// process's threads while it writes: createdump.exe dumps only the process that started it. Throws a
    /// <see cref="System.ComponentModel.Win32Exception"/> saying why when it cannot.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void WriteHeapDump(int id, string path)
    {
        const uint ProcessQueryInformation = 0x0400;
        const uint ProcessVmRead = 0x0010;
        // MiniDumpWithPrivateReadWriteMemory, DataSegs, HandleData, UnloadedModules, FullMemoryInfo, ThreadInfo, TokenInformation.
        const uint WithHeap = 0x200 | 0x1 | 0x4 | 0x20 | 0x800 | 0x1000 | 0x40000;
        using SafeProcessHandle process = Kernel32.OpenProcess(ProcessQueryInformation | ProcessVmRead, false, (uint)id);
        if (process.IsInvalid)
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
        using SafeFileHandle file = File.OpenHandle(path, FileMode.Create, FileAccess.ReadWrite);
        if (!MiniDumpWriteDump(process, (uint)id, file, WithHeap, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    // macOS: proc_pidinfo's regions with their files (struct proc_regionwithpathinfo), each given for a process of the
    // same user: the region at or after an address, its start and size, then the file's vnode and path.
    private const int ProcPidRegionPathInfo = 8;
    private const int RegionPathInfoSize = 1272;
    private const int RegionAddressOffset = 80;
    private const int RegionSizeOffset = 88;
    private const int RegionPathOffset = 248;

    private static unsafe string? RuntimeMac(int id)
    {
        byte* info = stackalloc byte[RegionPathInfoSize];
        ulong at = 0;
        // Bounded by the regions a process can have, should a region ever be given back for an address past its end.
        for (int regions = 0; regions < 1_000_000; regions++)
        {
            if (ProcPidInfo(id, ProcPidRegionPathInfo, at, info, RegionPathInfoSize) < RegionPathInfoSize)
            {
                return null;
            }
            ReadOnlySpan<byte> path = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(info + RegionPathOffset);
            if (path.EndsWith("/libcoreclr.dylib"u8))
            {
                return Encoding.UTF8.GetString(path);
            }
            ulong next = *(ulong*)(info + RegionAddressOffset) + *(ulong*)(info + RegionSizeOffset);
            if (next <= at)
            {
                return null;
            }
            at = next;
        }
        return null;
    }

    /// <summary>The .NET programs a debugger can attach to that a process started, or that those started in turn (the app
    /// dotnet watch runs, under the CLI's own processes), the nearest first. Read off the UI thread, as the list is.</summary>
    public static IReadOnlyList<DotnetProcess> Under(int ancestor)
    {
        List<(DotnetProcess Process, int Depth)> found = [];
        foreach ((int id, long? started) in Candidates())
        {
            if (id != ancestor && id != Environment.ProcessId && Depth(id, ancestor) is int depth && Read(id, started) is { } process)
            {
                found.Add((process, depth));
            }
        }
        return [.. found.DistinctBy(f => f.Process.Id).OrderBy(f => f.Depth).Select(f => f.Process)];
    }

    /// <summary>The program of a name among those a process started (<see cref="Under(int)"/>): the app dotnet watch runs now, which
    /// it ends and starts again as another process; null while it runs none.</summary>
    public static int? Under(int ancestor, string program) =>
        Under(ancestor).FirstOrDefault(p => p.Program.Equals(program, StringComparison.OrdinalIgnoreCase))?.Id;

    /// <summary>What a process started, and what that started in turn, in its own process group on macOS and Linux: what a
    /// terminal's Ctrl+C would reach with it. None on Windows.</summary>
    internal static IReadOnlyList<int> UnderInGroup(int process)
    {
        List<int> found = [];
        if (OperatingSystem.IsWindows() || GroupOf(process) is not (> 0 and int group))
        {
            return found;
        }
        List<(int Id, int? Parent)> each = [.. InGroup(group).Select(id => (id, ParentOf(id)))];
        HashSet<int> under = [process];
        for (bool more = true; more;)
        {
            more = false;
            foreach ((int id, int? parent) in each)
            {
                if (parent is int by && under.Contains(by) && under.Add(id))
                {
                    found.Add(id);
                    more = true;
                }
            }
        }
        return found;
    }

    /// <summary>The processes a process started that still run, any program's, by id (a console wrapper's program). Read off
    /// the UI thread: each process's parent is a call into the system.</summary>
    public static IReadOnlyList<int> StartedBy(int parent)
    {
        List<int> started = [];
        foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id != parent && ParentOf(process.Id) == parent)
                {
                    started.Add(process.Id);
                }
            }
        }
        return started;
    }

    /// <summary>Whether a terminal's shell has the terminal to itself, no program it started running in front of it: on
    /// macOS and Linux its process group is the terminal's foreground one (a job it runs takes the terminal while it runs),
    /// on Windows it runs no program it started. Null where the system will not say (the process gone, no terminal). Off
    /// the UI thread: on Windows each process it started is a call into the system.</summary>
    public static bool? ShellInFront(int shell)
    {
        if (OperatingSystem.IsWindows())
        {
            return StartedUnderWindows(shell) is { } started ? started.Count == 0 : null;
        }
        return TerminalOf(shell) is { } terminal ? terminal.Front == terminal.Own : null;
    }

    /// <summary>The foreground process group of a process's terminal, and its own, on macOS and Linux; null where the system
    /// will not say (the process gone, no terminal).</summary>
    private static unsafe (int Front, int Own)? TerminalOf(int process)
    {
        if (OperatingSystem.IsMacOS())
        {
            byte* info = stackalloc byte[BsdInfoSize];
            return ProcPidInfo(process, ProcPidTbsdInfo, 0, info, BsdInfoSize) == BsdInfoSize && (int)*(uint*)(info + BsdTerminalGroupOffset) is > 0 and int front
                ? (front, (int)*(uint*)(info + BsdGroupOffset)) : null;
        }
        return ProcStat.Of(process) is { TerminalGroup: > 0 } stat ? (stat.TerminalGroup, stat.Group) : null;
    }

    /// <summary>What a terminal's shell runs that a person sees in it (<see cref="TerminalPrograms"/>): the first of the group
    /// in front of it, and each program it started that is stopped; on Windows each it started. A few calls into the system,
    /// so it may be asked as a window closes.</summary>
    internal static IReadOnlyList<int> InTerminalOf(int shell)
    {
        if (OperatingSystem.IsWindows())
        {
            return StartedUnderWindows(shell) ?? [];
        }
        List<int> found = [];
        if (TerminalOf(shell) is { } terminal && terminal.Front != terminal.Own && InGroup(terminal.Front) is { Count: > 0 } front)
        {
            // The group is named for the program that began it, which may have ended before the rest of its pipe.
            found.Add(front.Contains(terminal.Front) ? terminal.Front : front.Max());
        }
        found.AddRange(StoppedUnder(shell).Where(id => !found.Contains(id)));
        return found;
    }

    /// <summary>The programs a process started that a signal stopped (Ctrl+Z), on macOS and Linux.</summary>
    private static unsafe List<int> StoppedUnder(int parent)
    {
        List<int> found = [];
        if (OperatingSystem.IsMacOS())
        {
            const int StartedByOnly = 6;
            int* ids = stackalloc int[256];
            int listed = Math.Clamp(ProcListPids(StartedByOnly, (uint)parent, ids, 256 * sizeof(int)) / sizeof(int), 0, 256);
            byte* info = stackalloc byte[ShortBsdInfoSize];
            for (int i = 0; i < listed; i++)
            {
                if (ids[i] > 0 && ProcPidInfo(ids[i], ProcPidtShortBsdInfo, 0, info, ShortBsdInfoSize) == ShortBsdInfoSize && *(uint*)(info + ShortBsdStatusOffset) == StoppedStatus)
                {
                    found.Add(ids[i]);
                }
            }
            return found;
        }
        foreach (int id in Processes)
        {
            if (id > 0 && ProcStat.Of(id) is { State: 'T' } stat && stat.Parent == parent)
            {
                found.Add(id);
            }
        }
        return found;
    }

    /// <summary>The programs a Windows process started that still run, from one listing of the system's, each its own only
    /// where it began no earlier, as Windows gives a gone parent's id to a later process; null where the process is gone.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static List<int>? StartedUnderWindows(int parent)
    {
        using SafeProcessHandle top = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)parent);
        if (top.IsInvalid || Kernel32.BeganAt(top) is not { } began)
        {
            return null;
        }
        List<int> found = [];
        foreach ((int child, int of) in Kernel32.Processes())
        {
            if (of != parent || child == parent)
            {
                continue;
            }
            using SafeProcessHandle opened = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)child);
            if (!opened.IsInvalid && Kernel32.BeganUnder(opened, parent, began) is not null)
            {
                found.Add(child);
            }
        }
        return found;
    }

    /// <summary>Whether a program in front of a terminal's shell runs a shell on another machine (<see cref="RemoteShells.Runs"/>),
    /// so what is printed names that machine's files: on macOS and Linux any process of the terminal's foreground process group
    /// but the shell's own (an ssh a script started is in the script's group); on Windows, whose consoles have no such group,
    /// any program the shell started or those started in turn. Null where the system will not say (the process gone, no
    /// terminal). Off the UI thread: each process is a call into the system.</summary>
    public static bool? ElsewhereInFront(int shell)
    {
        if (OperatingSystem.IsWindows())
        {
            return RemoteUnderWindows(shell);
        }
        return TerminalOf(shell) is { } terminal ? terminal.Front != terminal.Own && InGroup(terminal.Front).Any(id => RemoteShells.Runs(ArgumentsOf(id))) : null;
    }

    /// <summary>A process's arguments as it started, its program first: KERN_PROCARGS2's on macOS, /proc's on Linux, its
    /// command line's words on Windows; none where they cannot be read (gone, another user's).</summary>
    internal static IReadOnlyList<string> ArgumentsOf(int id)
    {
        if (OperatingSystem.IsWindows())
        {
            using SafeProcessHandle opened = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)id);
            return opened.IsInvalid || Kernel32.ExecutableOf(opened) is not { } program ? [] : [program, .. DotnetProcess.Words(Kernel32.CommandLineOf(opened) ?? string.Empty).Skip(1)];
        }
        if (OperatingSystem.IsMacOS())
        {
            return MacStarted(id).Arguments;
        }
        try
        {
            return File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{id}/cmdline")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether a Windows process started a program that runs a shell on another machine, or one it started did in
    /// turn, a few deep, each told by its program and the arguments it was given: the system's processes listed once, and
    /// only those the walk reaches opened, each its parent's only where it began no earlier (Windows keeps a gone parent's
    /// id, which a later process may be given). Null where the process is gone.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool? RemoteUnderWindows(int ancestor)
    {
        using SafeProcessHandle top = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)ancestor);
        if (top.IsInvalid || Kernel32.BeganAt(top) is not { } began)
        {
            return null;
        }
        List<(int Child, int Parent)> listed = Kernel32.Processes();
        Dictionary<int, long> level = new() { [ancestor] = began };
        for (int depth = 0; depth < 4 && level.Count > 0; depth++)
        {
            Dictionary<int, long> next = [];
            foreach ((int child, int parent) in listed)
            {
                if (child == parent || !level.TryGetValue(parent, out long parentBegan))
                {
                    continue;
                }
                using SafeProcessHandle opened = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)child);
                if (opened.IsInvalid || Kernel32.BeganUnder(opened, parent, parentBegan) is not { } childBegan)
                {
                    continue;
                }
                if (RemoteShells.Runs(ArgumentsOf(child)))
                {
                    return true;
                }
                next[child] = childBegan;
            }
            level = next;
        }
        return false;
    }

    /// <summary>Whether a process is a program, or one it started, itself or through another. Off the UI thread: each process's
    /// parent is a call into the system.</summary>
    public static bool IsOf(int process, int program) => process == program || Depth(process, program) is not null;

    /// <summary>How many parents up from a process its ancestor is, or null when it is none of its nearest few.</summary>
    private static int? Depth(int id, int ancestor)
    {
        int at = id;
        for (int depth = 1; depth <= 8; depth++)
        {
            if (ParentOf(at) is not int parent || parent <= 0 || parent == at)
            {
                return null;
            }
            if (parent == ancestor)
            {
                return depth;
            }
            at = parent;
        }
        return null;
    }

    /// <summary>Whether a process serves builds and outlives the one that started it: an MSBuild node, or a C# compiler
    /// server.</summary>
    internal static bool ServesBuilds(int id) => Describe(id) is { CommandLine: { } command }
        && (command.Contains("/nodemode:", StringComparison.OrdinalIgnoreCase) || command.Contains("VBCSCompiler", StringComparison.Ordinal));

    /// <summary>The process that started a process, or null when it has gone or the system will not say.</summary>
    internal static int? ParentOf(int id)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ParentWindows(id);
            }
            if (OperatingSystem.IsMacOS())
            {
                return ParentMac(id);
            }
            return ProcStat.Of(id)?.Parent;
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Each process whose runtime opened a debugger's transport, with the start its pipes were made for: on macOS
    /// and Linux each process the system lists whose pipe of its id and start (<see cref="RuntimeFiles"/>) is in the
    /// temporary folder, asked by that name, so the folder's other files, killed programs' among them, are never read; on
    /// Windows each diagnostic port's pipe, which goes with its process.</summary>
    private static IEnumerable<(int Id, long? Started)> Candidates()
    {
        if (!OperatingSystem.IsWindows())
        {
            string folder = Path.GetTempPath();
            foreach (int id in Listed())
            {
                if (StartKey(id) is long started && File.Exists(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"clr-debug-pipe-{id}-{started}-in"))))
                {
                    yield return (id, started);
                }
            }
            yield break;
        }
        string[] names;
        try
        {
            names = Directory.GetFiles(@"\\.\pipe\");
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            yield break;
        }
        foreach (string name in names)
        {
            if (DiagnosticPort().Match(Path.GetFileName(name)) is { Success: true } match && int.TryParse(match.Groups["id"].ValueSpan, CultureInfo.InvariantCulture, out int id))
            {
                yield return (id, null);
            }
        }
    }

    /// <summary>Adds to <paramref name="found"/> each process whose runtime has its files (<see cref="RuntimeFiles"/>) in this
    /// process's temporary folder, its diagnostic socket or its debugger's pipe, with the start they are named for: asked by
    /// those names, as <see cref="Candidates"/> asks, so the folder's other files are never read, and of each process only
    /// while it is new to the looks (<see cref="RuntimeFileLooks"/>), so a look costs the listing alone. None on Windows.</summary>
    internal static void WithRuntimeFiles(List<(int Id, long Started)> found)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        string temporary = Path.GetTempPath();
        lock (FileLooks)
        {
            FileLooks.Look(ListedInto(ref listing), temporary, found);
        }
    }

    private static readonly RuntimeFileLooks FileLooks = new(StartKey, ImageOf, HoldsRuntimeFiles, LineageFolderOf);

    /// <summary>The buffer each look lists the processes into, made larger as the machine runs more (under <see cref="FileLooks"/>).</summary>
    private static int[] listing = [];

    /// <summary>Whether a process's runtime has its diagnostic socket or its debugger's pipe in <paramref name="temporary"/>,
    /// this process's temporary folder, or in <paramref name="own"/>, the one its environment names (<see cref="LineageFolderOf"/>).</summary>
    private static bool HoldsRuntimeFiles(int id, long started, string temporary, string? own) =>
        Holds(temporary, id, started) || own is not null && Holds(own, id, started);

    /// <summary>Whether a process's runtime files are in <paramref name="folder"/>, each path written in UTF-8 on the stack
    /// and asked of the system as it is, so a look's question of a process new to it makes no string.</summary>
    private static unsafe bool Holds(string folder, int id, long started)
    {
        Span<byte> path = stackalloc byte[1024];
        string apart = folder.EndsWith('/') ? string.Empty : "/";
        foreach ((string name, string end) in (ReadOnlySpan<(string, string)>)[("dotnet-diagnostic", "socket"), ("clr-debug-pipe", "in")])
        {
            if (!System.Text.Unicode.Utf8.TryWrite(path, CultureInfo.InvariantCulture, $"{folder}{apart}{name}-{id}-{started}-{end}\0", out _))
            {
                // A folder too long for the stack's room is asked as a string.
                if (File.Exists(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{name}-{id}-{started}-{end}"))))
                {
                    return true;
                }
                continue;
            }
            fixed (byte* named = path)
            {
                if (Libc.Access(named, Libc.IsThere) == 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>What a variable of a Passenger's lineage starts with in an environment (<see cref="Lifeline.LineageVariable"/>).</summary>
    private static readonly byte[] LineagePrefix = Encoding.UTF8.GetBytes(Lifeline.LineageVariable + "=");

    private static readonly byte[] TemporaryPrefix = "TMPDIR="u8.ToArray();

    /// <summary>The temporary folder a process of a Passenger's lineage keeps its runtime's files in, as the image it runs now
    /// names it (<see cref="LineageFolderIn"/>), with that image: its folder null for one of no lineage; none where its
    /// environment cannot be read (<see cref="FromImage"/>), so whether it is of the lineage is not known.</summary>
    internal static (long Image, string? Folder)? LineageFolderOf(int id) => FromImage(id, static entries => LineageFolderIn(entries));

    /// <summary>The folder the first TMPDIR names among <paramref name="entries"/>, an environment's variables each ending with
    /// a NUL (up to an empty one), as <see cref="VariableOf"/> reads it, else <see cref="RuntimeTemporary"/>, where a lineage's
    /// variable is among them too; null otherwise. No string is made but the folder's.</summary>
    internal static string? LineageFolderIn(ReadOnlySpan<byte> entries)
    {
        bool lineage = false;
        ReadOnlySpan<byte> folder = default;
        while (!entries.IsEmpty)
        {
            int end = entries.IndexOf((byte)0);
            ReadOnlySpan<byte> entry = end < 0 ? entries : entries[..end];
            if (entry.IsEmpty)
            {
                break;
            }
            lineage |= entry.StartsWith(LineagePrefix);
            folder = folder.IsEmpty && entry.StartsWith(TemporaryPrefix) ? entry[TemporaryPrefix.Length..] : folder;
            entries = end < 0 ? default : entries[(end + 1)..];
        }
        return !lineage ? null : folder.IsEmpty ? RuntimeTemporary : Encoding.UTF8.GetString(folder);
    }

    /// <summary>A Linux process's environment as it started, whole, in a buffer rented from the shared pool (a larger one
    /// taken while it fills one), which the caller gives back: its length in <paramref name="length"/>; null for one gone or
    /// unreadable.</summary>
    private static byte[]? LinuxEnvironmentRented(int id, out int length)
    {
        length = 0;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            using FileStream environ = new(string.Create(CultureInfo.InvariantCulture, $"/proc/{id}/environ"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
            for (int got; (got = environ.Read(buffer, length, buffer.Length - length)) > 0;)
            {
                length += got;
                if (length == buffer.Length)
                {
                    byte[] larger = ArrayPool<byte>.Shared.Rent(2 * buffer.Length);
                    buffer.AsSpan(0, length).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = larger;
                }
            }
            return buffer;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            ArrayPool<byte>.Shared.Return(buffer);
            return null;
        }
    }

    /// <summary>Every process the system lists now, on macOS and Linux, in <paramref name="into"/>, made larger where it
    /// cannot hold them; the listing makes nothing once it can, but on Linux /proc's walk.</summary>
    private static unsafe ReadOnlySpan<int> ListedInto(ref int[] into)
    {
        if (!OperatingSystem.IsMacOS())
        {
            int count = 0;
            foreach (int id in Processes)
            {
                if (id <= 0)
                {
                    continue;
                }
                if (count == into.Length)
                {
                    Array.Resize(ref into, Math.Max(256, 2 * into.Length));
                }
                into[count++] = id;
            }
            return into.AsSpan(0, count);
        }
        const int AllProcesses = 1;
        // Room for those started since the system said how many there are.
        int needed = ProcListPids(AllProcesses, 0, null, 0) / sizeof(int) + 64;
        if (into.Length < needed)
        {
            into = new int[needed * 2];
        }
        fixed (int* buffer = into)
        {
            int bytes = ProcListPids(AllProcesses, 0, buffer, into.Length * sizeof(int));
            return bytes <= 0 ? [] : into.AsSpan(0, Math.Min(bytes / sizeof(int), into.Length));
        }
    }

    /// <summary>Every process the system lists now, on macOS and Linux.</summary>
    private static unsafe IReadOnlyList<int> Listed()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return [.. Processes.Where(id => id > 0)];
        }
        const int AllProcesses = 1;
        // Room for those started since the system said how many there are.
        int[] ids = new int[ProcListPids(AllProcesses, 0, null, 0) / sizeof(int) + 64];
        fixed (int* buffer = ids)
        {
            int bytes = ProcListPids(AllProcesses, 0, buffer, ids.Length * sizeof(int));
            return bytes <= 0 ? [] : [.. ids.Take(Math.Min(bytes / sizeof(int), ids.Length)).Where(id => id > 0)];
        }
    }

    /// <summary>A process as the system describes it, or null when it has gone, or is not the one its pipes were made for.</summary>
    private static DotnetProcess? Read(int id, long? started)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindows(id);
            }
            if (OperatingSystem.IsMacOS())
            {
                return ReadMac(id, started);
            }
            return ReadLinux(id, started);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
        {
            return null;
        }
    }

    // macOS: proc_pidinfo's BSD side, proc_pidpath and sysctl's KERN_PROCARGS2, each given for a process of the same user.
    private const int ProcPidTbsdInfo = 3;
    private const int BsdInfoSize = 136;
    private const int BsdParentOffset = 16;

    /// <summary>proc_pidinfo's short BSD side (PROC_PIDT_SHORTBSDINFO), which it gives for any user's process.</summary>
    private const int ProcPidtShortBsdInfo = 13;
    private const int ShortBsdInfoSize = 64;
    private const int ShortBsdStatusOffset = 12;

    /// <summary>The BSD side's status of a process that has ended and waits for its parent (SZOMB).</summary>
    private const uint ZombieStatus = 5;

    /// <summary>Its status of one a signal stopped (SSTOP).</summary>
    private const uint StoppedStatus = 4;

    /// <summary>ESRCH: no process has the id, or none but a zombie, which has no task.</summary>
    private const int NoSuchProcess = 3;

    private const int BsdUidOffset = 20;
    private const int BsdGroupOffset = 100;
    private const int BsdTerminalGroupOffset = 112;
    private const int BsdStartOffset = 120;

    private static unsafe int? ParentMac(int id)
    {
        byte* info = stackalloc byte[BsdInfoSize];
        return ProcPidInfo(id, ProcPidTbsdInfo, 0, info, BsdInfoSize) == BsdInfoSize ? (int)*(uint*)(info + BsdParentOffset) : null;
    }

    private static unsafe DotnetProcess? ReadMac(int id, long? started)
    {
        byte* info = stackalloc byte[BsdInfoSize];
        if (ProcPidInfo(id, ProcPidTbsdInfo, 0, info, BsdInfoSize) != BsdInfoSize)
        {
            return null;
        }
        long began = *(long*)(info + BsdStartOffset);
        if (started is long expected && expected != began)
        {
            return null;
        }
        uint uid = *(uint*)(info + BsdUidOffset);
        IReadOnlyList<string> arguments = MacStarted(id).Arguments;
        string? executable = Libc.ExecutableOf(id);
        string name = executable is not null ? Path.GetFileName(executable)
            : arguments.Count > 0 ? Path.GetFileName(arguments[0])
            : id.ToString(CultureInfo.InvariantCulture);
        return new DotnetProcess(id, name, Joined(arguments), UserName(uid), uid == Libc.EffectiveUserId()) { ExecutablePath = executable };
    }

    /// <summary>A process's arguments and environment as it started, from KERN_PROCARGS2 (<see cref="Started"/>); none where
    /// the system gives none.</summary>
    private static (IReadOnlyList<string> Arguments, IReadOnlyList<string> Environment) MacStarted(int id)
    {
        if (MacStartedRented(id, out int length) is not { } buffer)
        {
            return ([], []);
        }
        try
        {
            return Started(buffer.AsSpan(0, length));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private const int CtlKern = 1;

    /// <summary>KERN_PROCARGS2's record of how a process started (<see cref="Started"/>), its length in
    /// <paramref name="length"/>, in a buffer rented from the shared pool, which the caller gives back; null where the system
    /// gives none. Asked first with no buffer, the system says the record's own size, so a read takes that much room rather
    /// than the most any record may hold (KERN_ARGMAX, a megabyte).</summary>
    private static unsafe byte[]? MacStartedRented(int id, out int length)
    {
        const int KernProcArgs2 = 49;
        int* query = stackalloc int[3];
        query[0] = CtlKern;
        query[1] = KernProcArgs2;
        query[2] = id;
        nuint size = 0;
        length = 0;
        if (SysCtl(query, 3, null, &size, null, 0) != 0 || size == 0 || size > int.MaxValue)
        {
            return null;
        }
        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)size);
        fixed (byte* into = buffer)
        {
            size = (nuint)buffer.Length;
            if (SysCtl(query, 3, into, &size, null, 0) == 0 && size > 0)
            {
                length = (int)size;
                return buffer;
            }
        }
        ArrayPool<byte>.Shared.Return(buffer);
        return null;
    }

    /// <summary>The environment's variables in a record of how a process started (<see cref="Started"/>): what follows its
    /// executable's path, the padding and its arguments.</summary>
    internal static ReadOnlySpan<byte> EnvironmentIn(ReadOnlySpan<byte> record)
    {
        if (record.Length < sizeof(int))
        {
            return default;
        }
        int count = BitConverter.ToInt32(record);
        int at = Past(record, sizeof(int));
        while (at < record.Length && record[at] == 0)
        {
            at++;
        }
        for (int argument = 0; argument < count && at < record.Length; argument++)
        {
            at = Past(record, at);
        }
        return record[at..];

        static int Past(ReadOnlySpan<byte> record, int at) => record[at..].IndexOf((byte)0) is >= 0 and int length ? at + length + 1 : record.Length;
    }

    /// <summary>KERN_PROCARGS2's record of how a process started: its count of arguments, the executable's path, padding,
    /// each argument, then each variable of its environment up to an empty one, every string ending with a NUL. What it
    /// holds, as far as it goes.</summary>
    internal static (IReadOnlyList<string> Arguments, IReadOnlyList<string> Environment) Started(ReadOnlySpan<byte> record)
    {
        if (record.Length < sizeof(int))
        {
            return ([], []);
        }
        int count = BitConverter.ToInt32(record);
        int at = sizeof(int);
        // The executable's path, then the padding after it.
        Next(record, ref at);
        while (at < record.Length && record[at] == 0)
        {
            at++;
        }
        List<string> arguments = [];
        while (arguments.Count < count && at < record.Length)
        {
            arguments.Add(Next(record, ref at));
        }
        List<string> environment = [];
        while (at < record.Length && record[at] != 0)
        {
            environment.Add(Next(record, ref at));
        }
        return (arguments, environment);

        static string Next(ReadOnlySpan<byte> record, ref int at)
        {
            int length = record[at..].IndexOf((byte)0);
            string text = Encoding.UTF8.GetString(record.Slice(at, length < 0 ? record.Length - at : length));
            at = length < 0 ? record.Length : at + length + 1;
            return text;
        }
    }

    /// <summary>A user's name, or their number when the system names none.</summary>
    private static string UserName(uint uid) => Libc.Account(uid).Name ?? uid.ToString(CultureInfo.InvariantCulture);

    // Linux: /proc.

    private static DotnetProcess? ReadLinux(int id, long? started)
    {
        string folder = string.Create(CultureInfo.InvariantCulture, $"/proc/{id}");
        if (started is long expected && ProcStat.Of(id)?.Started != expected)
        {
            return null;
        }
        string[] arguments = File.ReadAllText($"{folder}/cmdline").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        string name;
        string? executable = null;
        try
        {
            executable = new FileInfo($"{folder}/exe").LinkTarget;
            name = Path.GetFileName(executable ?? File.ReadAllText($"{folder}/comm").Trim());
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            name = arguments.Length > 0 ? Path.GetFileName(arguments[0]) : File.ReadAllText($"{folder}/comm").Trim();
        }
        uint uid = 0;
        foreach (string line in File.ReadLines($"{folder}/status"))
        {
            if (line.StartsWith("Uid:", StringComparison.Ordinal))
            {
                uid = uint.Parse(line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[2], CultureInfo.InvariantCulture);
                break;
            }
        }
        return new DotnetProcess(id, name, Joined(arguments), UserName(uid), uid == Libc.EffectiveUserId()) { ExecutablePath = executable };
    }

    /// <summary>Arguments as one command line, as a command is shown (<see cref="ChildProcesses.Quote"/>).</summary>
    private static string Joined(IEnumerable<string> arguments) => string.Join(' ', arguments.Select(ChildProcesses.Quote));

    // Windows: the process opened for limited queries, which a process of another user allows unless it is protected.

    private const uint WaitTimeout = 0x102;

    /// <summary>A process's parent, where it began no later than the process (<see cref="Kernel32.BeganUnder"/>).</summary>
    private static int? ParentWindows(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)id);
        if (process.IsInvalid || Kernel32.ParentOf(process) is not { } parent)
        {
            return null;
        }
        using SafeProcessHandle above = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)parent);
        return !above.IsInvalid && Kernel32.BeganAt(above) is { } began && Kernel32.BeganUnder(process, parent, began) is not null ? parent : null;
    }

    private static DotnetProcess? ReadWindows(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)id);
        if (process.IsInvalid)
        {
            // Protected, or another user's the system will not describe: listed by its id, as the debugger may still be let in.
            return new DotnetProcess(id, id.ToString(CultureInfo.InvariantCulture), string.Empty, string.Empty, false);
        }
        string? executable = Kernel32.ExecutableOf(process);
        string name = executable is not null ? Path.GetFileName(executable) : string.Create(CultureInfo.InvariantCulture, $"{id}");
        (string user, bool mine) = Owner(process);
        return new DotnetProcess(id, name, Kernel32.CommandLineOf(process) ?? string.Empty, user, mine) { ExecutablePath = executable };
    }

    /// <summary>The processor a process runs as on Windows, its own or one Windows emulates (<see cref="Kernel32.ProcessorOf"/>);
    /// null where it is gone or Windows will not say, and off Windows.</summary>
    public static Architecture? ProcessorOf(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)id);
        return process.IsInvalid ? null : Kernel32.ProcessorOf(process);
    }

    /// <summary>Whether a process runs as a 32-bit program on 64-bit Windows (an x86 program's apphost, or the x86 dotnet);
    /// false where it does not, it is gone or Windows will not say, and off Windows.</summary>
    public static bool Runs32Bit(int id) => ProcessorOf(id) is Architecture.X86;

    private static (string User, bool Mine) Owner(SafeProcessHandle process)
    {
        if (!OperatingSystem.IsWindows() || !Kernel32.OpenProcessToken(process, Kernel32.TokenQuery, out SafeAccessTokenHandle token))
        {
            return (string.Empty, false);
        }
        using (token)
        {
            using WindowsIdentity owner = new(token.DangerousGetHandle());
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            string name = owner.Name;
            return (name[(name.LastIndexOf('\\') + 1)..], owner.User is { } sid && sid == me.User);
        }
    }

    [LibraryImport("libc", EntryPoint = "proc_pidinfo", SetLastError = true)]
    private static unsafe partial int ProcPidInfo(int pid, int flavor, ulong argument, byte* buffer, int size);

    [LibraryImport("libc", EntryPoint = "proc_listpids")]
    private static unsafe partial int ProcListPids(int type, uint argument, int* buffer, int size);

    /// <summary>getpgid: a process's group, or -1 for one gone.</summary>
    [LibraryImport("libc", EntryPoint = "getpgid")]
    private static partial int GroupOf(int pid);

    [LibraryImport("libc", EntryPoint = "sysctl")]
    private static unsafe partial int SysCtl(int* name, uint length, byte* old, nuint* oldLength, byte* value, nuint valueLength);

    [LibraryImport("libc", EntryPoint = "getegid")]
    private static partial uint GetEffectiveGroupId();

    /// <summary>This process's user and group ids as "uid:gid" on macOS and Linux (a container given them reads what this
    /// user's files allow); null on Windows.</summary>
    public static string? UserAndGroup => OperatingSystem.IsWindows() ? null : $"{Libc.EffectiveUserId()}:{GetEffectiveGroupId()}";

    [LibraryImport("dbghelp.dll", EntryPoint = "MiniDumpWriteDump", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MiniDumpWriteDump(SafeProcessHandle process, uint id, SafeFileHandle file, uint type, IntPtr exception, IntPtr stream, IntPtr callback);
}
