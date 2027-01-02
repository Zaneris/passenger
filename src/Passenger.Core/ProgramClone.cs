using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A Windows program's memory and threads as they stood at a moment (PssCaptureSnapshot, Windows 8.1 on), its pages
/// shared until either side writes: the program is held while Windows takes it, for milliseconds, and never while it is
/// read or written to a file. Should this process end meanwhile, Windows lets go of the clone, and nothing of the program
/// is left held.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class ProgramClone : IDisposable
{
    /// <summary>PSS_CAPTURE_*: a copy of its memory, its handles, its threads and their registers.</summary>
    private const uint Whole = 0x1 | 0x4 | 0x8 | 0x10 | 0x20 | 0x40 | 0x80 | 0x100 | 0x200;

    /// <summary>PSS_CREATE_*: out of the program's job where that lets it, its pages given back as it goes.</summary>
    private const uint Apart = 0x04000000 | 0x08000000 | 0x20000000 | 0x80000000;

    private const uint AllAccess = 0x1FFFFF;

    private readonly uint id;
    private nint snapshot;

    private ProgramClone(uint id, nint snapshot)
    {
        this.id = id;
        this.snapshot = snapshot;
    }

    /// <summary>CONTEXT_ALL of the processor this process is of, which the program must be of too.</summary>
    private static uint Registers => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X86 => 0x1003F,
        Architecture.Arm64 => 0x40001F,
        _ => 0x10001F,
    };

    /// <summary>The program as it stands now; a <see cref="Win32Exception"/> says why Windows took none.</summary>
    public static ProgramClone Take(int id)
    {
        using SafeProcessHandle program = Kernel32.OpenProcess(AllAccess, false, (uint)id);
        if (program.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        int refused = PssCaptureSnapshot(program, Whole | Apart, Registers, out nint taken);
        return refused == 0 ? new ProgramClone((uint)id, taken) : throw new Win32Exception(refused);
    }

    /// <summary>Writes what <see cref="DotnetProcesses.WriteHeapDump"/> writes of a program, of the clone; a
    /// <see cref="Win32Exception"/> says why it could not.</summary>
    public unsafe void WriteHeapDump(string path)
    {
        using SafeFileHandle file = File.OpenHandle(path, FileMode.Create, FileAccess.ReadWrite);
        nint* callback = stackalloc nint[] { (nint)(delegate* unmanaged<nint, byte*, int*, int>)&Asked, 0 };
        if (!MiniDumpWriteDump(snapshot, id, file, DotnetProcesses.WithHeap, 0, 0, callback))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>What dbghelp asks as it writes: whether the process it was given is a clone (MINIDUMP_CALLBACK_INPUT, packed by 4: an
    /// id, a handle, then the question), to which S_FALSE says yes; everything else goes its own way.</summary>
    [UnmanagedCallersOnly]
    private static unsafe int Asked(nint parameter, byte* input, int* output)
    {
        const int IsProcessSnapshot = 16;
        const int False = 1;
        if (*(int*)(input + sizeof(int) + sizeof(nint)) == IsProcessSnapshot)
        {
            *output = False;
        }
        return 1;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref snapshot, 0) is var taken and not 0)
        {
            _ = PssFreeSnapshot(-1, taken);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial int PssCaptureSnapshot(SafeProcessHandle process, uint flags, uint registers, out nint snapshot);

    [LibraryImport("kernel32.dll")]
    private static partial int PssFreeSnapshot(nint process, nint snapshot);

    [LibraryImport("dbghelp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool MiniDumpWriteDump(nint process, uint id, SafeFileHandle file, uint type, nint exception, nint stream, nint* callback);
}
