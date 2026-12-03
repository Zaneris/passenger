using Passenger.Core;

namespace Passenger.Dap;

/// <summary>Why a program started to record records nothing where shared memory had no room for its recorder's region (a
/// container's /dev/shm), as the debugger and Passenger each say it for the regions they make.</summary>
public static class RecorderRoom
{
    /// <summary>The words where shared memory is short of the smallest region; null where it is not, or nothing bounds it.</summary>
    public static Words? Short() => RecorderRegion.SharedMemoryFree() is long free && free < RecorderRegion.SmallestSize
        ? DebuggerWords.RecordingNoSharedMemory(Sizes.Words(free), Sizes.Words(RecorderRegion.SmallestSize))
        : null;
}
