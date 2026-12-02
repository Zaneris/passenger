using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>The region a recorded program's recorder shares with the debugger (<see cref="RecorderLayout"/>), made by the
/// debugger before the program starts, under a name the program's environment gives the recorder: shared memory on macOS
/// and Linux, which the recorder lets go of by its name once it has it mapped, and a section of the paging file on
/// Windows. It lives in memory alone, so nothing of the ring is written to a disk.</summary>
internal sealed unsafe partial class RecorderRegion : IDisposable
{
    private static int made;

    private readonly MemoryMappedFile? section;
    private readonly MemoryMappedViewAccessor? view;
    private byte* at;
    private bool unlinked;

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

    /// <summary>The recorder this adapter carries beside it (or in a macOS bundle's Resources), built for its system and
    /// processor; null where it carries none, built where no cargo was.</summary>
    public static string? Carried
    {
        get
        {
            string file = OperatingSystem.IsWindows() ? "passenger_recorder.dll" : OperatingSystem.IsMacOS() ? "libpassenger_recorder.dylib" : "libpassenger_recorder.so";
            string beside = Path.Combine(AppContext.BaseDirectory, "recorder", file);
            string resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Resources", "debugger", "recorder", file));
            return File.Exists(beside) ? beside : File.Exists(resources) ? resources : null;
        }
    }

    /// <summary>The variable that names the region to the recorder.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_RECORDER";

    /// <summary>The class id the runtime loads the recorder as, which its factory answers to.</summary>
    public const string ProfilerClass = "{3C2B6F0A-7E21-4D5B-9F4E-2A6C8D1B5E70}";

    /// <summary>The variables that load the recorder at <paramref name="library"/> as the program's runtime starts, reading
    /// the region <paramref name="name"/> names.</summary>
    public static IReadOnlyDictionary<string, string> Variables(string library, string name) => new Dictionary<string, string>
    {
        [RuntimeVariables.ClrEnableProfiling] = "1",
        [RuntimeVariables.ClrProfiler] = ProfilerClass,
        [RuntimeVariables.ClrProfilerPath] = library,
        [Variable] = name,
    };

    /// <summary>Whether an environment loads a profiler of its own, which the runtime takes in the recorder's place.</summary>
    public static bool ProfilerNamed(IReadOnlyDictionary<string, string> environment) =>
        environment.Any(entry => (entry.Key.Equals(RuntimeVariables.EnableProfiling, StringComparison.OrdinalIgnoreCase)
            || entry.Key.Equals(RuntimeVariables.ClrEnableProfiling, StringComparison.OrdinalIgnoreCase)) && entry.Value.Trim() == "1");

    /// <summary>Makes a region of the default sizes, its header written; null where the system gives none.</summary>
    public static RecorderRegion? Make(long ringSize = RecorderLayout.DefaultRingSize)
    {
        long modules = RecorderLayout.HeaderSize;
        long plans = modules + RecorderLayout.DefaultModules * RecorderLayout.Module.Size;
        long functions = plans + RecorderLayout.DefaultPlansSize;
        long threads = functions + (long)RecorderLayout.DefaultFunctions * RecorderLayout.Function.Size;
        long ring = Aligned(threads + (long)RecorderLayout.DefaultThreads * RecorderLayout.ThreadSize(RecorderLayout.DefaultFramesPerThread), RecorderLayout.DefaultChunkSize);
        long size = ring + ringSize;
        string unique = $"{Environment.ProcessId}-{Interlocked.Increment(ref made)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
        RecorderRegion? region = OperatingSystem.IsWindows() ? Section($@"Local\passenger-recorder-{unique}", size) : Shared($"/psr-{unique}", size);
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
        region.Write32(RecorderLayout.Header.FunctionsCapacity, RecorderLayout.DefaultFunctions);
        region.Write64(RecorderLayout.Header.ThreadsOffset, (ulong)threads);
        region.Write32(RecorderLayout.Header.ThreadsCapacity, RecorderLayout.DefaultThreads);
        region.Write32(RecorderLayout.Header.FramesPerThread, RecorderLayout.DefaultFramesPerThread);
        region.Write64(RecorderLayout.Header.RingOffset, (ulong)ring);
        region.Write64(RecorderLayout.Header.RingSize, (ulong)ringSize);
        region.Write32(RecorderLayout.Header.ChunkSize, RecorderLayout.DefaultChunkSize);
        return region;
    }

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

    private static RecorderRegion? Shared(string name, long size)
    {
        int descriptor;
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
        if (Truncate(descriptor, size) != 0)
        {
            Libc.Close(descriptor);
            UnlinkShared(name);
            return null;
        }
        nint mapped = Map(0, (nuint)size, ReadAndWrite, SharedMapping, descriptor, 0);
        Libc.Close(descriptor);
        if (mapped == -1)
        {
            UnlinkShared(name);
            return null;
        }
        return new RecorderRegion(name, (byte*)mapped, size, null, null);
    }

    private const int ReadWrite = 2;
    private static readonly int CreateExclusive = OperatingSystem.IsMacOS() ? 0x200 | 0x800 : 0x40 | 0x80;
    private const uint OwnerOnly = 0x180;
    private const int ReadAndWrite = 3;
    private const int SharedMapping = 1;

    [LibraryImport("libc", EntryPoint = "shm_open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenShared(string name, int flags, uint mode);

    [LibraryImport("libc", EntryPoint = "shm_open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenSharedOnStack(string name, int flags, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, uint mode);

    [LibraryImport("libc", EntryPoint = "shm_unlink", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnlinkShared(string name);

    [LibraryImport("libc", EntryPoint = "ftruncate", SetLastError = true)]
    private static partial int Truncate(int descriptor, long length);

    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    private static partial nint Map(nint address, nuint length, int protection, int flags, int descriptor, long offset);

    [LibraryImport("libc", EntryPoint = "munmap", SetLastError = true)]
    private static partial int Unmap(nint address, nuint length);

    /// <summary>Lets go of the region's name, which the recorder does itself as it maps it; on macOS and Linux a name left
    /// would hold the memory until the machine restarts.</summary>
    public void LetGoOfName()
    {
        if (!unlinked && section is null)
        {
            unlinked = true;
            UnlinkShared(Name);
        }
    }

    public void Dispose()
    {
        if (at is null)
        {
            return;
        }
        LetGoOfName();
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
            throw new ArgumentOutOfRangeException(nameof(offset), $"{offset} + {length} lies outside the recorder's region of {Size}");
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
