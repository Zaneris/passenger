using Passenger.App.Mcp;

namespace Passenger.UnitTests.Mcp;

/// <summary>How many Passengers answer about other worktrees at once, and which makes room for another.</summary>
public sealed class WorktreeRoomTests
{
    [Theory]
    [InlineData(4, 2)]
    [InlineData(32, 2)]
    [InlineData(64, 3)]
    [InlineData(256, 4)]
    public void Two_run_on_any_machine_and_more_only_where_its_memory_holds_them(int gigabytes, int most) =>
        Assert.Equal(most, WorktreeRoom.Most(gigabytes * 1024L * 1024 * 1024));

    [Fact]
    public void The_one_unused_longest_makes_room_and_none_that_answers_or_was_asked_a_moment_ago()
    {
        TimeSpan rested = WorktreeRoom.Resting;
        Assert.Equal(1, WorktreeRoom.MakingRoom([(false, rested), (false, rested * 3), (true, rested * 9), (false, rested * 2)]));
        Assert.Equal(-1, WorktreeRoom.MakingRoom([(true, rested * 9), (false, rested - TimeSpan.FromSeconds(1))]));
    }
}
