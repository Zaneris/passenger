using System.Diagnostics;

namespace Passenger.Core;

/// <summary>Errors said again and again with the same type from the same place, as a render loop says one at every tick:
/// each written whole the first time, then counted, its count said in one line once it has come no more for
/// <see cref="Quiet"/> (<see cref="Quieted"/>), or when asked (<see cref="Ended"/>); one that comes back after its count
/// was said is named in a line, not written whole again. Any thread; its moments are <see cref="Stopwatch"/> timestamps.</summary>
public sealed class RepeatedErrors(TimeSpan quiet)
{
    /// <summary>The most errors remembered as written whole; past it, one that comes back is written whole again.</summary>
    private const int Remembered = 256;

    private readonly Lock gate = new();
    private readonly Dictionary<string, Run> runs = new(StringComparer.Ordinal);
    private readonly HashSet<string> written = new(StringComparer.Ordinal);

    public TimeSpan Quiet { get; } = quiet;

    /// <summary>Whether an error came again since it was written, its count still to be said.</summary>
    public bool Counting
    {
        get
        {
            lock (gate)
            {
                return runs.Values.Any(run => run.More > 0);
            }
        }
    }

    /// <summary>The lines to write for <paramref name="error"/> come at <paramref name="at"/>, <paramref name="said"/> the
    /// log's words before it: the error whole, or its name where it was written whole before, or none while it repeats;
    /// after the counts of any other error quiet since.</summary>
    public IReadOnlyList<string> Heard(string said, Exception error, long at)
    {
        string named = $"{said} {error.GetType().FullName} at {PlaceOf(error)}";
        List<string> lines = [];
        lock (gate)
        {
            EndQuiet(at, lines);
            if (runs.TryGetValue(named, out Run? run))
            {
                run.More++;
                run.Last = at;
                return lines;
            }
            runs[named] = new Run(at);
            bool before = written.Contains(named);
            if (!before && written.Count < Remembered)
            {
                written.Add(named);
            }
            lines.Add(before ? $"{named}, again" : $"{said} {error}");
        }
        return lines;
    }

    /// <summary>The counts of the errors that came no more for <see cref="Quiet"/> before <paramref name="now"/>, each
    /// ended.</summary>
    public IReadOnlyList<string> Quieted(long now)
    {
        List<string> lines = [];
        lock (gate)
        {
            EndQuiet(now, lines);
        }
        return lines;
    }

    /// <summary>The counts of every error that came again since it was written, each ended, whether or not it still comes.</summary>
    public IReadOnlyList<string> Ended()
    {
        List<string> lines = [];
        lock (gate)
        {
            foreach ((string named, Run run) in runs)
            {
                Count(named, run, lines);
            }
            runs.Clear();
        }
        return lines;
    }

    /// <summary>Where an error was thrown: its stack's first frame, or "an unknown place" for one never thrown.</summary>
    public static string PlaceOf(Exception error)
    {
        string? first = error.StackTrace?.Split('\n', 2)[0].Trim();
        return string.IsNullOrEmpty(first) ? "an unknown place" : first.StartsWith("at ", StringComparison.Ordinal) ? first[3..] : first;
    }

    private void EndQuiet(long now, List<string> lines)
    {
        foreach ((string named, Run run) in runs)
        {
            if (Stopwatch.GetElapsedTime(run.Last, now) >= Quiet)
            {
                Count(named, run, lines);
                runs.Remove(named);
            }
        }
    }

    private static void Count(string named, Run run, List<string> lines)
    {
        if (run.More > 0)
        {
            lines.Add($"{named}: {Numbers.Said(run.More)} times more in {Durations.Said(Stopwatch.GetElapsedTime(run.First, run.Last))}");
        }
    }

    /// <summary>One error's run of repeats: when it was written, when it last came, and how many times it came since.</summary>
    private sealed class Run(long at)
    {
        public long First { get; } = at;

        public long Last { get; set; } = at;

        public int More { get; set; }
    }
}
