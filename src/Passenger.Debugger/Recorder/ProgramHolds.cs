using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>The stretches the debugger held the program, on <see cref="System.Diagnostics.Stopwatch"/>'s clock: each from an
/// event it stopped for, or a stop asked of it, to the continue that let its own code run again, so an evaluation run in the
/// meantime (a condition's, a tracepoint's) is held too. A recorded time less the holds before it is the program's own
/// (<see cref="RecorderClock"/>). A stop is heard on the runtime's callback thread, a continue on the engine's.</summary>
internal sealed class ProgramHolds
{
    private readonly Lock gate = new();

    /// <summary>The holds ended since those folded, oldest first, each with the time held before its end.</summary>
    private readonly List<(long Start, long End, long HeldBy)> ended = [];

    /// <summary>The time held by the holds folded away (<see cref="Fold"/>), all of them before any ended since.</summary>
    private long folded;

    /// <summary>When the hold under way began; null while the program runs its own code.</summary>
    private long? open;

    /// <summary>When the latest stop was heard: one heard after a continue was asked is a hold of its own.</summary>
    private long latest = long.MinValue;

    /// <summary>The program stopped at <paramref name="at"/>, for an event or a stop asked of it: a hold begins there where
    /// none is under way.</summary>
    public void Stopped(long at)
    {
        lock (gate)
        {
            latest = Math.Max(latest, at);
            open ??= at;
        }
    }

    /// <summary>A continue asked at <paramref name="asked"/> let the program's own code run: the hold under way ends there,
    /// as the program may run before the continue is answered, and a stop heard after it, which the continue never let go,
    /// begins the next.</summary>
    public void Went(long asked)
    {
        lock (gate)
        {
            if (open is not long start || asked <= start)
            {
                return;
            }
            ended.Add((start, asked, HeldBy(ended.Count) + asked - start));
            open = latest > asked ? latest : null;
        }
    }

    /// <summary>Whether a stop was heard after <paramref name="at"/>: one a continue asked then let the program run to.</summary>
    public bool StoppedSince(long at)
    {
        lock (gate)
        {
            return latest > at;
        }
    }

    /// <summary>When the hold under way began, the moment the program stands stopped since; null while it runs.</summary>
    public long? Since
    {
        get
        {
            lock (gate)
            {
                return open;
            }
        }
    }

    /// <summary>The time held before <paramref name="at"/>: every hold ended by then, and of one under way at it the part
    /// before it. Asked only of a time no earlier than the last <see cref="Fold"/>.</summary>
    public long HeldBefore(long at)
    {
        lock (gate)
        {
            int after = Sorted.FirstAfter(ended, hold => hold.End, at);
            long held = HeldBy(after);
            long? within = after < ended.Count ? ended[after].Start : open;
            return within is long start && start < at ? held + at - start : held;
        }
    }

    /// <summary>Whether the program stood held at <paramref name="at"/>, within a hold ended since the last <see cref="Fold"/>
    /// or the one under way: none of its own code runs then, only what the debugger's evaluations call.</summary>
    public bool HeldAt(long at)
    {
        lock (gate)
        {
            int after = Sorted.FirstAfter(ended, hold => hold.End, at);
            return (after < ended.Count ? ended[after].Start : open) is long start && start <= at;
        }
    }

    /// <summary>Folds the holds ended into one sum, once the times asked of later are past them all: a recording read at a
    /// stop asks next of what the program runs from it.</summary>
    public void Fold()
    {
        lock (gate)
        {
            folded = HeldBy(ended.Count);
            ended.Clear();
        }
    }

    /// <summary>The time held by the first <paramref name="count"/> holds ended, and those folded before them.</summary>
    private long HeldBy(int count) => count > 0 ? ended[count - 1].HeldBy : folded;
}
