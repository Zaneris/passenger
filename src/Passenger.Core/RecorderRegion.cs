using System.Collections.Concurrent;
using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Passenger.Core;

/// <summary>The region a recorded program's recorder shares with the debugger (<see cref="RecorderLayout"/>), made before
/// the program starts by what starts it, under a name the program's environment gives the recorder: shared memory on macOS
/// and Linux, whose name the last to open it lets go of (<see cref="RecorderLayout.Header.Openers"/>), else its maker, else
/// a later Passenger (<see cref="LetGoOfLeft"/>), and a section of the paging file on Windows. It lives in memory alone, so
/// nothing of the ring is written to a disk.</summary>
public sealed unsafe partial class RecorderRegion : IDisposable
{
    private static int made;

    private readonly MemoryMappedFile? section;
    private readonly MemoryMappedViewAccessor? view;
    private byte* at;
    private bool unlinked;

    /// <summary>Whether this process made it, and so lets go of its name as it is done with it.</summary>
    private bool maker;

    private RecorderRegion(string name, byte* at, long size, MemoryMappedFile? section, MemoryMappedViewAccessor? view)
    {
        Name = name;
        this.at = at;
        Size = size;
        this.section = section;
        this.view = view;
    }

    /// <summary>The name the recorder opens it by.</summary>
    public string Name { get; }

    public long Size { get; }

    /// <summary>The size of its ring of records.</summary>
    public long RingSize => (long)Read64(RecorderLayout.Header.RingSize);

    /// <summary>The variable that names the region to the recorder.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_RECORDER";

    /// <summary>The class id the runtime loads the recorder as, which its factory answers to.</summary>
    public const string ProfilerClass = "{3C2B6F0A-7E21-4D5B-9F4E-2A6C8D1B5E70}";

    /// <summary>The variables that load the recorder at <paramref name="library"/> as the program's runtime starts, taking
    /// this region.</summary>
    public IReadOnlyDictionary<string, string> Variables(string library) => new Dictionary<string, string>
    {
        [RuntimeVariables.ClrEnableProfiling] = "1",
        [RuntimeVariables.ClrProfiler] = ProfilerClass,
        [RuntimeVariables.ClrProfilerPath] = library,
        [Variable] = Name,
    };

    /// <summary>Whether an environment loads a profiler of its own, which the runtime takes in the recorder's place.</summary>
    public static bool ProfilerNamed(IReadOnlyDictionary<string, string> environment) =>
        environment.Any(entry => (entry.Key.Equals(RuntimeVariables.EnableProfiling, StringComparison.OrdinalIgnoreCase)
            || entry.Key.Equals(RuntimeVariables.ClrEnableProfiling, StringComparison.OrdinalIgnoreCase)) && entry.Value.Trim() == "1");

    /// <summary>Whether a program this process starts with <paramref name="environment"/>, beside what it inherits of this
    /// process's own, loads a profiler of its own (<see cref="ProfilerNamed"/> in either), so it records nothing.</summary>
    public static bool ProfilerNamedStarting(IReadOnlyDictionary<string, string> environment) =>
        ProfilerNamed(environment) || ProfilerNamed(Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value ?? string.Empty));

    /// <summary>The smallest ring a region is made with, where shared memory has no room for a bigger one.</summary>
    public const long SmallestRingSize = 1L << 20;

    /// <summary>The smallest region made, its ring <see cref="SmallestRingSize"/>.</summary>
    public static long SmallestSize => Parts(RecorderLayout.DefaultFunctions).Ring + SmallestRingSize;

    /// <summary>Where each of a region's parts begins, its ring last, at the default sizes and <paramref name="functionCount"/>
    /// functions.</summary>
    private static (long Modules, long Plans, long Functions, long Threads, long Ring) Parts(int functionCount)
    {
        long modules = RecorderLayout.HeaderSize;
        long plans = modules + RecorderLayout.DefaultModules * RecorderLayout.Module.Size;
        long functions = plans + RecorderLayout.DefaultPlansSize;
        long threads = functions + (long)functionCount * RecorderLayout.Function.Size;
        return (modules, plans, functions, threads, Aligned(threads + (long)RecorderLayout.DefaultThreads * RecorderLayout.ThreadSize(RecorderLayout.DefaultFramesPerThread), RecorderLayout.DefaultChunkSize));
    }

    /// <summary>Makes a region of the default sizes, its header written, which <paramref name="openers"/> open by its name (the recorder
    /// alone, or the debugger too where it attaches later), following <paramref name="functions"/> functions, with
    /// <paramref name="readsSize"/> bytes for what their code reads. Where shared memory is short (a container's /dev/shm), its
    /// ring is the biggest down to <see cref="SmallestRingSize"/> it holds whole, that of reads as much smaller, at last
    /// none; null where the system gives none, or no room for that (<see cref="SharedMemoryFree"/>).</summary>
    public static RecorderRegion? Make(int openers = 1, long ringSize = RecorderLayout.DefaultRingSize, int functions = RecorderLayout.DefaultFunctions, long readsSize = 0)
    {
        LetGoOfLeft();
        for (long ring = ringSize; ; ring /= 2)
        {
            bool smallest = ring / 2 < Math.Min(ringSize, SmallestRingSize);
            RecorderRegion? made = Make(openers, ring, functions, readsSize / (ringSize / ring), out bool roomless);
            if (made is null && roomless && smallest && readsSize > 0)
            {
                made = Make(openers, ring, functions, 0, out roomless);
            }
            if (made is not null || !roomless || smallest)
            {
                return made;
            }
        }
    }

    /// <summary>How many bytes of shared memory the system has free for a region, where it lies in a file system that can
    /// run out (Linux's /dev/shm); null elsewhere, where the system's memory alone bounds it.</summary>
    public static long? SharedMemoryFree()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        try
        {
            return new DriveInfo(SharedMemoryFolder).AvailableFreeSpace;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Where Linux's C library makes shared memory: a file system of its own, which a container sizes.</summary>
    private const string SharedMemoryFolder = "/dev/shm";

    /// <summary>What begins the name of every region in shared memory, its maker's process id after it.</summary>
    private const string Named = "psr-";

    /// <summary>Where the names of the regions in shared memory are found: Linux's own folder of it; on macOS, which lists
    /// none, a folder of the user's in which each is noted by an empty file before it is made; null on Windows, whose
    /// sections go with the last process holding them.</summary>
    public static string? Names() => OperatingSystem.IsLinux() ? SharedMemoryFolder
        : OperatingSystem.IsMacOS() ? Path.Combine(UserTemporary.Folder(), "passenger-recorder") : null;

    /// <summary>Lets go of the regions of this user's whose maker no longer runs, killed before the program it was made for
    /// opened it (<see cref="Names"/>): a name left holds the region's memory until the machine restarts. Asked as Passenger
    /// starts, as a debugger ends and before a region is made.</summary>
    public static void LetGoOfLeft()
    {
        if (Names() is not { } names || !Directory.Exists(names))
        {
            return;
        }
        try
        {
            foreach (string left in Directory.EnumerateFiles(names, Named + "*"))
            {
                string name = Path.GetFileName(left);
                if (UserTemporary.OwnerOf(name.AsSpan(Named.Length)) is int maker && maker != Environment.ProcessId && !DotnetProcesses.Runs(maker) && UnixFileMetadata.HolderOf(left)?.Owner == Libc.EffectiveUserId())
                {
                    Unlink("/" + name);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            PassengerLog.Write($"The recorder's regions left in {names} could not be looked through: {error.Message}");
        }
    }

    /// <summary>The names in shared memory this process made and has not let go of.</summary>
    private static readonly ConcurrentDictionary<string, bool> Held = new(StringComparer.Ordinal);

    /// <summary>Lets go of every name this process made and still holds, as it ends: a debugger ends without its session's
    /// own end where the program had yet to start.</summary>
    public static void LetGoOfHeld()
    {
        foreach (string name in Held.Keys)
        {
            Unlink(name);
        }
    }

    /// <summary>Notes a region about to be made, where the system lists none (<see cref="Names"/>).</summary>
    private static void Note(string name)
    {
        Held.TryAdd(name, true);
        if (!OperatingSystem.IsMacOS() || Names() is not { } names)
        {
            return;
        }
        try
        {
            File.Create(Path.Combine(UserTemporary.Own(names), name[1..])).Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            PassengerLog.Write($"The recorder's region {name} is not noted, so it stays until the machine restarts should its debugger be killed first: {error.Message}");
        }
    }

    /// <summary>Lets go of a name in shared memory, gone already or not, and of its note.</summary>
    private static void Unlink(string name)
    {
        UnlinkShared(name);
        Held.TryRemove(name, out _);
        if (OperatingSystem.IsMacOS() && Names() is { } names)
        {
            try
            {
                File.Delete(Path.Combine(names, name[1..]));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The note alone stays, for the next look.
            }
        }
    }

    private static RecorderRegion? Make(int openers, long ringSize, int functionCount, long readsSize, out bool roomless)
    {
        roomless = false;
        (long modules, long plans, long functions, long threads, long ring) = Parts(functionCount);
        long size = ring + ringSize + readsSize;
        string unique = string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Interlocked.Increment(ref made)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}");
        RecorderRegion? region = OperatingSystem.IsWindows() ? Section($@"Local\passenger-recorder-{unique}", size) : Shared($"/{Named}{unique}", size, out roomless);
        if (region is null)
        {
            return null;
        }
        region.Write32(RecorderLayout.Header.Magic, RecorderLayout.Magic);
        region.Write32(RecorderLayout.Header.Version, RecorderLayout.Version);
        region.Write64(RecorderLayout.Header.Size, (ulong)size);
        region.Write32(RecorderLayout.Header.ObjectBytes, RecorderLayout.DefaultObjectBytes);
        region.Write64(RecorderLayout.Header.ModulesOffset, (ulong)modules);
        region.Write32(RecorderLayout.Header.ModulesCapacity, RecorderLayout.DefaultModules);
        region.Write64(RecorderLayout.Header.PlansOffset, (ulong)plans);
        region.Write64(RecorderLayout.Header.PlansCapacity, RecorderLayout.DefaultPlansSize);
        // A plan's offset 0 says a method has none.
        region.Write64(RecorderLayout.Header.PlansUsed, 8);
        region.Write64(RecorderLayout.Header.FunctionsOffset, (ulong)functions);
        region.Write32(RecorderLayout.Header.FunctionsCapacity, (uint)functionCount);
        region.Write64(RecorderLayout.Header.ThreadsOffset, (ulong)threads);
        region.Write32(RecorderLayout.Header.ThreadsCapacity, RecorderLayout.DefaultThreads);
        region.Write32(RecorderLayout.Header.FramesPerThread, RecorderLayout.DefaultFramesPerThread);
        region.Write64(RecorderLayout.Header.RingOffset, (ulong)ring);
        region.Write64(RecorderLayout.Header.RingSize, (ulong)ringSize);
        region.Write64(RecorderLayout.Header.ReadsOffset, readsSize == 0 ? 0 : (ulong)(ring + ringSize));
        region.Write64(RecorderLayout.Header.ReadsSize, (ulong)readsSize);
        region.Write32(RecorderLayout.Header.ChunkSize, RecorderLayout.DefaultChunkSize);
        region.Write32(RecorderLayout.Header.Openers, (uint)openers);
        region.maker = true;
        return region;
    }

    /// <summary>Opens the region another made under <paramref name="name"/>, counted among its openers; null where it is gone
    /// or of another layout.</summary>
    public static RecorderRegion? Open(string name)
    {
        RecorderRegion? region = OperatingSystem.IsWindows() ? ExistingSection(name) : ExistingShared(name);
        if (region is null)
        {
            return null;
        }
        if (region.Read32(RecorderLayout.Header.Magic) != RecorderLayout.Magic || region.Read32(RecorderLayout.Header.Version) != RecorderLayout.Version
            || region.Read64(RecorderLayout.Header.Size) != (ulong)region.Size)
        {
            region.Dispose();
            return null;
        }
        ref uint opened = ref *(uint*)(region.at + RecorderLayout.Header.Opened);
        if (Interlocked.Increment(ref opened) >= region.Read32(RecorderLayout.Header.Openers))
        {
            region.LetGoOfName();
        }
        return region;
    }

    /// <summary>The process that took the region, 0 before one has.</summary>
    public int ProcessId => (int)Read32(RecorderLayout.Header.ProcessId);

    private static long Aligned(long offset, long to) => (offset + to - 1) / to * to;

    private static RecorderRegion? Section(string name, long size)
    {
        MemoryMappedFile? section = null;
        try
        {
            section = MemoryMappedFile.CreateNew(name, size, MemoryMappedFileAccess.ReadWrite);
            MemoryMappedViewAccessor view = section.CreateViewAccessor(0, size, MemoryMappedFileAccess.ReadWrite);
            byte* pointer = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            return new RecorderRegion(name, pointer + view.PointerOffset, size, section, view);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            section?.Dispose();
            return null;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static RecorderRegion? ExistingSection(string name)
    {
        MemoryMappedFile? section = null;
        try
        {
            section = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.ReadWrite);
            MemoryMappedViewAccessor view = section.CreateViewAccessor(0, 0, MemoryMappedFileAccess.ReadWrite);
            byte* pointer = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            long size = Math.Min(view.Capacity, (long)System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(pointer + view.PointerOffset + RecorderLayout.Header.Size, 8)));
            return new RecorderRegion(name, pointer + view.PointerOffset, size, section, view);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FileNotFoundException)
        {
            section?.Dispose();
            return null;
        }
    }

    private static RecorderRegion? ExistingShared(string name)
    {
        int descriptor;
        try
        {
            descriptor = OpenShared(name, ReadWrite, 0);
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        if (descriptor < 0)
        {
            return null;
        }
        // The header says how big the region is.
        nint first = Map(0, 4096, ReadAndWrite, SharedMapping, descriptor, 0);
        long size = first == -1 ? 0 : (long)System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>((byte*)first + RecorderLayout.Header.Size, 8));
        if (first != -1)
        {
            Unmap(first, 4096);
        }
        nint mapped = size >= 4096 ? Map(0, (nuint)size, ReadAndWrite, SharedMapping, descriptor, 0) : -1;
        Libc.Close(descriptor);
        return mapped == -1 ? null : new RecorderRegion(name, (byte*)mapped, size, null, null);
    }

    /// <summary>A region in shared memory under <paramref name="name"/>; on Linux its memory taken whole as it is made, so no
    /// write into it later finds /dev/shm full (a bus error for the program writing), <paramref name="roomless"/> where it
    /// had no room for it.</summary>
    private static RecorderRegion? Shared(string name, long size, out bool roomless)
    {
        roomless = false;
        int descriptor;
        Note(name);
        try
        {
            // shm_open's mode is variadic on macOS, which arm64 passes on the stack, past the registers the padding fills.
            descriptor = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? OpenSharedOnStack(name, CreateExclusive | ReadWrite, 0, 0, 0, 0, 0, 0, OwnerOnly)
                : OpenShared(name, CreateExclusive | ReadWrite, OwnerOnly);
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        if (descriptor < 0)
        {
            return null;
        }
        int taken = Truncate(descriptor, size) != 0 ? -1 : OperatingSystem.IsLinux() ? Allocate(descriptor, 0, size) : 0;
        if (taken != 0)
        {
            roomless = taken == NoSpace;
            Libc.Close(descriptor);
            Unlink(name);
            return null;
        }
        nint mapped = Map(0, (nuint)size, ReadAndWrite, SharedMapping, descriptor, 0);
        Libc.Close(descriptor);
        if (mapped == -1)
        {
            Unlink(name);
            return null;
        }
        return new RecorderRegion(name, (byte*)mapped, size, null, null);
    }

    private const int ReadWrite = 2;
    private static readonly int CreateExclusive = OperatingSystem.IsMacOS() ? 0x200 | 0x800 : 0x40 | 0x80;
    private const uint OwnerOnly = 0x180;
    private const int ReadAndWrite = 3;
    private const int SharedMapping = 1;

    /// <summary>ENOSPC, as Linux numbers it.</summary>
    private const int NoSpace = 28;

    [LibraryImport("libc", EntryPoint = "shm_open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenShared(string name, int flags, uint mode);

    [LibraryImport("libc", EntryPoint = "shm_open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenSharedOnStack(string name, int flags, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, uint mode);

    [LibraryImport("libc", EntryPoint = "shm_unlink", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnlinkShared(string name);

    [LibraryImport("libc", EntryPoint = "ftruncate", SetLastError = true)]
    private static partial int Truncate(int descriptor, long length);

    /// <summary>Linux's posix_fallocate: 0, or the error it met.</summary>
    [LibraryImport("libc", EntryPoint = "posix_fallocate")]
    private static partial int Allocate(int descriptor, long offset, long length);

    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    private static partial nint Map(nint address, nuint length, int protection, int flags, int descriptor, long offset);

    [LibraryImport("libc", EntryPoint = "munmap", SetLastError = true)]
    private static partial int Unmap(nint address, nuint length);

    /// <summary>Lets go of the region's name, which the last to open it does itself; on macOS and Linux a name left would hold
    /// the memory until the machine restarts.</summary>
    private void LetGoOfName()
    {
        if (!unlinked && section is null)
        {
            unlinked = true;
            Unlink(Name);
        }
    }

    public void Dispose()
    {
        if (at is null)
        {
            return;
        }
        if (maker)
        {
            LetGoOfName();
        }
        if (view is not null)
        {
            view.SafeMemoryMappedViewHandle.ReleasePointer();
            view.Dispose();
            section?.Dispose();
        }
        else
        {
            Unmap((nint)at, (nuint)Size);
        }
        at = null;
    }

    private void Check(long offset, int length)
    {
        ObjectDisposedException.ThrowIf(at is null, this);
        if (offset < 0 || offset + length > Size)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), string.Create(CultureInfo.InvariantCulture, $"{offset} + {length} lies outside the recorder's region of {Size}"));
        }
    }

    public byte Read8(long offset)
    {
        Check(offset, 1);
        return at[offset];
    }

    public ushort Read16(long offset)
    {
        Check(offset, 2);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(at + offset, 2));
    }

    public uint Read32(long offset)
    {
        Check(offset, 4);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(new ReadOnlySpan<byte>(at + offset, 4));
    }

    public ulong Read64(long offset)
    {
        Check(offset, 8);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(at + offset, 8));
    }

    public void Write8(long offset, byte value)
    {
        Check(offset, 1);
        at[offset] = value;
    }

    public void Write16(long offset, ushort value)
    {
        Check(offset, 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(at + offset, 2), value);
    }

    public void Write32(long offset, uint value)
    {
        Check(offset, 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(new Span<byte>(at + offset, 4), value);
    }

    public void Write64(long offset, ulong value)
    {
        Check(offset, 8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(new Span<byte>(at + offset, 8), value);
    }

    /// <summary>The bytes at <paramref name="offset"/>, valid while the region is.</summary>
    public ReadOnlySpan<byte> Bytes(long offset, int length)
    {
        Check(offset, length);
        return new ReadOnlySpan<byte>(at + offset, length);
    }

    /// <summary>Writes bytes at <paramref name="offset"/>.</summary>
    public void Write(long offset, ReadOnlySpan<byte> bytes)
    {
        Check(offset, bytes.Length);
        bytes.CopyTo(new Span<byte>(at + offset, bytes.Length));
    }

    public RecorderLayout.States State => (RecorderLayout.States)Read32(RecorderLayout.Header.State);

    /// <summary>Sets or clears the debugger's flags, the recorder's kept.</summary>
    public void Set(RecorderLayout.States flags, bool on)
    {
        Check(RecorderLayout.Header.State, 4);
        ref uint state = ref *(uint*)(at + RecorderLayout.Header.State);
        if (on)
        {
            Interlocked.Or(ref state, (uint)flags);
        }
        else
        {
            Interlocked.And(ref state, ~(uint)flags);
        }
    }
}
