using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>Which of a run's kept moments a timeline request answers with: all of them, those from a place, those round a
/// moment by its number, or the newest, each window held inside the moments kept.</summary>
public class TimelineWindowTests
{
    /// <summary>Ten moments kept, numbered 21 to 30, the older ones let go.</summary>
    private static (int First, int Count) Window(TimelineArguments asked) => asked.WindowOf(10, at => 21 + at);

    [Fact]
    public void A_window_answers_all_a_place_a_moments_neighbours_or_the_newest_within_those_kept() => Cases.All(
        ("no count answers every moment", () => Assert.Equal((0, 10), Window(new TimelineArguments()))),
        ("a count alone answers the newest", () => Assert.Equal((6, 4), Window(new TimelineArguments(Count: 4)))),
        ("a place answers from it, cut at the newest", () => Assert.Equal((8, 2), Window(new TimelineArguments(Count: 4, From: 8)))),
        ("a moment's number answers those round it", () => Assert.Equal((2, 4), Window(new TimelineArguments(Count: 4, Around: 25)))),
        ("round the oldest or the newest stays within those kept", () =>
        {
            Assert.Equal((0, 4), Window(new TimelineArguments(Count: 4, Around: 21)));
            Assert.Equal((6, 4), Window(new TimelineArguments(Count: 4, Around: 30)));
        }),
        ("a count past those kept answers them all", () => Assert.Equal((0, 10), Window(new TimelineArguments(Count: 50, Around: 25)))));
}
