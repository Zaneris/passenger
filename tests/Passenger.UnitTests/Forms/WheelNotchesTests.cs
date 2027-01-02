using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A Windows Forms program is told of a wheel and a trackpad in whole notches alone, as very many divide what they are told by 120 in whole numbers.</summary>
public sealed class WheelNotchesTests
{
    [Theory]
    [InlineData(0.1, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(6, 2)]
    [InlineData(30, 10)]
    public void Each_step_of_a_macs_wheel_is_a_notch_at_once_and_a_quick_one_several(double lines, int notches)
    {
        WheelNotches wheel = new();
        foreach (int way in new[] { 1, 1, -1 })
        {
            Assert.Equal(way * notches * WheelNotches.Notch, wheel.AddLines(way * lines));
        }
        Assert.Equal(0, wheel.AddLines(0));
    }

    [Fact]
    public void A_wheel_that_gives_whole_notches_is_told_as_it_turns()
    {
        WheelNotches wheel = new();
        Assert.Equal([120, 240, -120, 120], new[] { 1.0, 2, -1, 1 }.Select(wheel.Add));
    }

    [Theory]
    [InlineData(1.0 / 8)]
    [InlineData(1.0 / 50)]
    [InlineData(1.0 / 3)]
    [InlineData(0.7)]
    public void Fine_steps_are_added_up_with_none_lost(double step)
    {
        const int Steps = 1000;
        foreach (int way in new[] { 1, -1 })
        {
            WheelNotches wheel = new();
            int told = 0;
            for (int i = 1; i <= Steps; i++)
            {
                int now = wheel.Add(way * step);
                Assert.True(now % WheelNotches.Notch == 0 && now * way >= 0, $"after {i} steps of {way * step} the program is told {now}");
                told += now;
                Assert.True(Math.Abs(((double)told / WheelNotches.Notch) - (way * step * i)) < 0.51, $"after {i} steps of {way * step} the program was told {told} in all");
            }
        }
    }

    [Fact]
    public void What_is_left_of_a_turn_goes_as_its_direction_changes()
    {
        WheelNotches wheel = new();
        Assert.Equal([0, 0, 120, 0, -120, 0, 0], new[] { 0.2, 0.2, 0.2, -0.4, -0.2, 0.2, 0.2 }.Select(wheel.Add));
    }
}
