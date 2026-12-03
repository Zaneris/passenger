using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>The stretches the debugger held the program, on <see cref="System.Diagnostics.Stopwatch"/>'s clock: each from an
/// event it stopped for, or a stop asked of it, to the continue that let its own code run again, so an evaluation run in the
/// meantime (a condition's, a tracepoint's) is held too; and the threads it held apart while the rest ran, each running an
/// evaluation of its own (one run with every thread let go, or one left running). A recorded time less the holds before it is
/// the program's own (<see cref="RecorderClock"/>). A stop is heard on the runtime's callback thread, a continue on the engine's.</summary>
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

    /// <summary>The threads held apart since those folded, each from the continue that let the rest of the program go to its
    /// evaluation's end, null while it runs.</summary>
    private readonly List<(int Thread, long Start, long? End)> apart = [];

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
            End(asked);
        }
    }

    /// <summary>A continue asked at <paramref name="asked"/> let the program go as <see cref="Went"/> does but on
    /// <paramref name="thread"/>, which runs an evaluation of the debugger's: that thread is held apart from then until the
    /// evaluation's end (<see cref="Returned"/>), its records the evaluation's, the others' the program's own.</summary>
    public void WentBut(int thread, long asked)
    {
        lock (gate)
        {
            End(asked);
            if (!apart.Exists(held => held.Thread == thread && held.End is null))
            {
                apart.Add((thread, asked, null));
            }
        }
    }

    /// <summary>The evaluation <paramref name="thread"/> was held apart for ended at <paramref name="at"/>: the thread runs
    /// the program's own code again.</summary>
    public void Returned(int thread, long at)
    {
        lock (gate)
        {
            int running = apart.FindIndex(held => held.Thread == thread && held.End is null);
            if (running >= 0)
            {
                apart[running] = apart[running] with { End = at };
            }
        }
    }

    /// <summary>Ends the hold under way at <paramref name="asked"/>, the next beginning at a stop heard after it.</summary>
    private void End(long asked)
    {
        if (open is not long start || asked <= start)
        {
            return;
        }
        ended.Add((start, asked, HeldBy(ended.Count) + asked - start));
        open = latest > asked ? latest : null;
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

    /// <summary>Whether <paramref name="thread"/> stood held at <paramref name="at"/>, within a hold of the program ended since
    /// the last <see cref="Fold"/> or the one under way, or held apart for an evaluation of its own: none of the program's own
    /// code runs on it then, only what the debugger's evaluations call.</summary>
    public bool HeldAt(long at, int thread)
    {
        lock (gate)
        {
            int after = Sorted.FirstAfter(ended, hold => hold.End, at);
            return (after < ended.Count ? ended[after].Start : open) is long start && start <= at
                || apart.Exists(held => held.Thread == thread && held.Start <= at && (held.End is not long end || at <= end));
        }
    }

    /// <summary>Folds the holds ended into one sum, and lets go of the threads' held apart that ended, once the times asked of
    /// later are past them all: a recording read at a stop asks next of what the program runs from it.</summary>
    public void Fold()
    {
        lock (gate)
        {
            folded = HeldBy(ended.Count);
            ended.Clear();
            apart.RemoveAll(held => held.End is not null);
        }
    }

    /// <summary>The time held by the first <paramref name="count"/> holds ended, and those folded before them.</summary>
    private long HeldBy(int count) => count > 0 ? ended[count - 1].HeldBy : folded;
}
