using Passenger.Editor;

namespace Passenger.UnitTests.Editor;

/// <summary>Autoscroll's speed along an axis, from the pointer's distance from the middle press along it: none within the
/// still zone either way, then toward the pointer, growing with the distance past the zone, and faster than in proportion
/// far out, so a long file is crossed with the pointer a hand's width away.</summary>
public class AutoscrollSpeedTests
{
    [Fact]
    public void Autoscroll_is_still_near_the_press_and_goes_toward_the_pointer_faster_the_farther_it_is() => Cases.All(
        ("Within the still zone autoscroll does not move", Within_the_still_zone_autoscroll_does_not_move),
        ("Past the still zone autoscroll goes toward the pointer either way alike", Past_the_still_zone_autoscroll_goes_toward_the_pointer_either_way_alike),
        ("Autoscroll goes faster the farther the pointer is and more than in proportion far out", Autoscroll_goes_faster_the_farther_the_pointer_is_and_more_than_in_proportion_far_out));

    private void Within_the_still_zone_autoscroll_does_not_move() => Cases.Each<double>(
        [0, 1, -1, AutoscrollSpeed.StillZone / 2, -AutoscrollSpeed.StillZone, AutoscrollSpeed.StillZone], distance =>
        Assert.True(AutoscrollSpeed.Of(distance) == 0, $"The pointer {distance} units from the press scrolled at {AutoscrollSpeed.Of(distance)} a second, where a hand at rest near it scrolls nothing"));

    private void Past_the_still_zone_autoscroll_goes_toward_the_pointer_either_way_alike() => Cases.Each<double>(
        [AutoscrollSpeed.StillZone + 1, 40, 150, 600], distance =>
        {
            double toward = AutoscrollSpeed.Of(distance);
            Assert.True(toward > 0, $"The pointer {distance} units past the press scrolled at {toward} a second, where it scrolls toward the pointer");
            Assert.True(AutoscrollSpeed.Of(-distance) == -toward,
                $"The pointer {distance} units before the press scrolled at {AutoscrollSpeed.Of(-distance)} a second, where after it it scrolls at {toward}: the two ways are not alike");
        });

    private void Autoscroll_goes_faster_the_farther_the_pointer_is_and_more_than_in_proportion_far_out()
    {
        double[] distances = [AutoscrollSpeed.StillZone + 1, 20, 40, 80, 160, 320, 640];
        double[] speeds = [.. distances.Select(AutoscrollSpeed.Of)];
        for (int i = 1; i < speeds.Length; i++)
        {
            Assert.True(speeds[i] > speeds[i - 1],
                $"The pointer {distances[i]} units from the press scrolled at {speeds[i]} a second, no faster than {speeds[i - 1]} at {distances[i - 1]}");
        }
        double near = AutoscrollSpeed.Of(AutoscrollSpeed.StillZone + 20);
        double far = AutoscrollSpeed.Of(AutoscrollSpeed.StillZone + 200);
        Assert.True(far > 10 * near, $"The pointer 200 units past the still zone scrolled at {far} a second, no more than ten times the {near} of 20 units past it, so far out it crosses a long file no faster than in proportion");
        Assert.True(near is > 20 and < 400, $"The pointer 20 units past the still zone scrolled at {near} units a second, where near the press it scrolls slowly enough to read, a line or more a second");
    }
}
