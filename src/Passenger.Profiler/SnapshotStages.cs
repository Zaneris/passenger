using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>The stages of a memory snapshot (<see cref="HeapHistory"/>), each told as it begins, in words that follow
/// "while" in a sentence for the person and for an agent (<see cref="SnapshotStages.Words"/>). Each request a stage makes of
/// the program's runtime has a limit of its own, and one past it fails the snapshot naming its stage.</summary>
public enum SnapshotStage
{
    /// <summary>The session that hears every collection from the run's first snapshot on, begun once.</summary>
    Following,

    /// <summary>The runtime's sampler, which tells when the dump held the program.</summary>
    Sampling,

    /// <summary>The dump written, by Passenger or by the program's runtime.</summary>
    Dumping,

    /// <summary>The full collection induced after the dump, and its end heard.</summary>
    Collecting,

    /// <summary>The dump read with the program's DAC.</summary>
    Reading,

    /// <summary>The runtime's own GC heap dump, for a program no other may read.</summary>
    Walking,
}

/// <summary>A memory snapshot's stages in words, and how long its dump may take.</summary>
public static class SnapshotStages
{
    /// <summary>A stage in words, a clause after "while".</summary>
    public static Words Words(SnapshotStage stage) => stage switch
    {
        SnapshotStage.Following => ProfilerWords.StageFollowing,
        SnapshotStage.Sampling => ProfilerWords.StageSampling,
        SnapshotStage.Dumping => ProfilerWords.StageDumping,
        SnapshotStage.Collecting => ProfilerWords.StageCollecting,
        SnapshotStage.Reading => ProfilerWords.StageReading,
        _ => ProfilerWords.StageWalking,
    };

    /// <summary>How long a heap's dump may take to write: generous for a heap of millions of objects, which take a minute or
    /// two, as much longer as <see cref="Core.Waits"/> says.</summary>
    public static TimeSpan DumpLimit => Core.Waits.Of(TimeSpan.FromMinutes(5));
}
