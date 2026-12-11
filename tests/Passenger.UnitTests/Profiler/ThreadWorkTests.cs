using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>An async operation's running time from the work a thread nests: a run inside another counts as its own only
/// its time, and work no operation counts keeps its own time in the run around it, however deep, each moment counted once.</summary>
public sealed class ThreadWorkTests
{
    [Fact]
    public void A_runs_time_is_its_work_less_the_runs_inside_it_and_work_no_run_counts_stays_in_the_run_around_it() => Cases.All(
        ("a run inline inside two pieces of uncounted work inside a run leaves the outer run the uncounted work's own time",
            () => Assert.Equal(new (int, double)[] { (1, 4), (0, 16) }, Ran((0, 0, 20), (-1, 2, 18), (-1, 4, 16), (1, 6, 10)))),
        ("a run inside a run inside uncounted work inside a run is counted once, by itself",
            () => Assert.Equal(new (int, double)[] { (2, 2), (1, 8), (0, 10) }, Ran((0, 0, 20), (-1, 2, 18), (1, 4, 14), (2, 6, 8)))));

    /// <summary>The runs' times as their pieces end, each piece (its run or -1, its start and end) nested in those before it.</summary>
    private static List<(int Run, double RanMs)> Ran(params (int Run, double From, double To)[] pieces)
    {
        ThreadWork work = new();
        foreach ((int run, double from, _) in pieces)
        {
            work.Begin(1, run, from);
        }
        List<(int Run, double RanMs)> ran = [];
        foreach ((_, _, double to) in Enumerable.Reverse(pieces))
        {
            if (work.End(1, to) is { } ended)
            {
                ran.Add(ended);
            }
        }
        return ran;
    }
}
