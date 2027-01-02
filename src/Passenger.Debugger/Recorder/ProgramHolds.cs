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

    /// <summary>When the latest event was heard, which only the program's running to it brings.</summary>
    private long latestEvent = long.MinValue;

    /// <summary>When each thread was held apart since those folded, oldest first, each from the continue that let the rest of the
    /// program go to its evaluation's end, null while it runs.</summary>
    private readonly Dictionary<int, List<(long Start, long? End)>> apart = [];

    /// <summary>A continue the program was seen neither running after nor stopped since (<see cref="Unseen"/>), with the
    /// threads an evaluation was left running on; null once an event or another continue settles it.</summary>
    private (long Asked, int[] Apart)? unseen;

    /// <summary>The program stopped at <paramref name="at"/>, for an event (<paramref name="heard"/>) or a stop asked of it: a
    /// hold begins there where none is under way. An event is heard only once the program ran to it, so a continue it was not
    /// seen running after let it go when it was asked.</summary>
    public void Stopped(long at, bool heard = false)
    {
        lock (gate)
        {
            latest = Math.Max(latest, at);
            latestEvent = heard ? Math.Max(latestEvent, at) : latestEvent;
            if (heard && unseen is (long asked, int[] left) && asked < at)
            {
                unseen = null;
                End(asked);
                foreach (int thread in left)
                {
                    HoldApart(thread, asked);
                }
            }
            open ??= at;
        }
    }

    /// <summary>A continue asked at <paramref name="asked"/> that the program was seen neither running after nor stopped
    /// since: it ran to its next event before the continue answered (as on Linux, the event not yet heard), or another stop
    /// still holds it. The hold under way ends there once an event is heard after it, or at once where one was heard after
    /// it already (the runtime's callback thread hears it beside the continue); a continue before then settles it in its
    /// place (<see cref="Went"/>, <see cref="StillHeld"/>).</summary>
    public void Unseen(long asked, IEnumerable<int> apartThreads)
    {
        lock (gate)
        {
            if (latestEvent <= asked)
            {
                unseen = (asked, [.. apartThreads]);
                return;
            }
            unseen = null;
            End(asked);
            foreach (int thread in apartThreads)
            {
                HoldApart(thread, asked);
            }
        }
    }

    /// <summary>A continue that let none of the program's own code run (an evaluation's, a queued event's): one before it
    /// that the program was not seen running after let nothing go either.</summary>
    public void StillHeld()
    {
        lock (gate)
        {
            unseen = null;
        }
    }

    /// <summary>A continue asked at <paramref name="asked"/> let the program's own code run: the hold under way ends there,
    /// as the program may run before the continue is answered, and a stop heard after it, which the continue never let go,
    /// begins the next.</summary>
    public void Went(long asked)
    {
        lock (gate)
        {
            unseen = null;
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
            unseen = null;
            End(asked);
            HoldApart(thread, asked);
        }
    }

    /// <summary>Holds <paramref name="thread"/> apart from <paramref name="asked"/>, where it is not held apart already.</summary>
    private void HoldApart(int thread, long asked)
    {
        if (!apart.TryGetValue(thread, out List<(long Start, long? End)>? held))
        {
            apart[thread] = held = [];
        }
        if (held is not [.., (_, null)])
        {
            held.Add((asked, null));
        }
    }

    /// <summary>The evaluation <paramref name="thread"/> was held apart for ended at <paramref name="at"/>: the thread runs
    /// the program's own code again.</summary>
    public void Returned(int thread, long at)
    {
        lock (gate)
        {
            if (apart.GetValueOrDefault(thread) is [.., (long start, null)] held)
            {
                held[^1] = (start, at);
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
                || apart.TryGetValue(thread, out List<(long Start, long? End)>? held) && Sorted.FirstAfter(held, each => each.Start, at) is > 0 and int next
                    && (held[next - 1].End is not long end || at <= end);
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
            foreach ((int thread, List<(long Start, long? End)> held) in apart.ToList())
            {
                if (held is [.., (_, null)])
                {
                    held.RemoveRange(0, held.Count - 1);
                }
                else
                {
                    apart.Remove(thread);
                }
            }
        }
    }

    /// <summary>The time held by the first <paramref name="count"/> holds ended, and those folded before them.</summary>
    private long HeldBy(int count) => count > 0 ? ended[count - 1].HeldBy : folded;
}
