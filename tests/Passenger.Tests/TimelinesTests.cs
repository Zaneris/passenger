using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Tests;

/// <summary>The timelines on the one time axis (#3363), apart from the windows that read what they show: the Debug window's
/// overview names the lane at the pointer, and draws a run's stop after stop, as a recording grows, making nothing new.</summary>
public sealed class TimelinesTests
{
    [AvaloniaFact]
    public void The_Debug_windows_overview_names_its_lanes_at_the_pointer_and_draws_a_growing_run_making_nothing_new()
    {
        Flow.StepApart<TimelinesTests>("the overview's tip names the lane at the pointer", t => t.The_overviews_tip_names_the_lane_at_the_pointer());
        Flow.StepApart<TimelinesTests>("the overview drawn as a run records allocates nothing new per frame", t => t.The_overview_drawn_as_a_run_records_allocates_nothing_new_per_frame());
    }

    /// <summary>The overview at the window's smallest width, its lanes named as the Debug window names them: the pointer on
    /// each lane's marks has the tip name that lane, off the lanes none, and the lanes named anew name the lane under a
    /// resting pointer in the new words.</summary>
    private void The_overviews_tip_names_the_lane_at_the_pointer()
    {
        TimelineOverview overview = new();
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 200, Content = new StackPanel { Children = { overview } } };
        window.Show();
        try
        {
            overview.NameLanes(ToolWindowWords.LaneCalls(4), ToolWindowWords.LanePassed(2), ToolWindowWords.LaneErrors(1));
            overview.Show(Run(40, 20), null);
            Ui.Settle();
            Ui.Draw();
            Control chart = overview.Axis;
            Words[] names = [ToolWindowWords.LaneCalls(4), ToolWindowWords.LanePassed(2), ToolWindowWords.LaneErrors(1)];
            for (int lane = 0; lane < names.Length; lane++)
            {
                Ui.Hover(chart, new Point(chart.Bounds.Width / 3, overview.Lanes.TopOf(lane) + (overview.Lanes.HeightOf(lane) / 2)));
                Assert.Equal(names[lane].Shown, ToolTip.GetTip(chart)?.ToString());
            }
            overview.NameLanes(ToolWindowWords.LaneCalls(5), ToolWindowWords.LanePassed(2), ToolWindowWords.LaneErrors(3));
            Assert.Equal(ToolWindowWords.LaneErrors(3).Shown, ToolTip.GetTip(chart)?.ToString());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The overview drawn into a picture of its own, so the bytes are its drawing's alone: drawn again with nothing
    /// new it allocates nothing, and drawn after each stop's read of a run that recorded on (as many stretches, the run a
    /// thousand times longer) it allocates as much as for the shorter run, its lanes and marks never held per moment.</summary>
    private void The_overview_drawn_as_a_run_records_allocates_nothing_new_per_frame()
    {
        TimelineOverview overview = new();
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 200, Content = new StackPanel { Children = { overview } } };
        window.Show();
        try
        {
            overview.NameLanes(ToolWindowWords.LaneCalls(4), ToolWindowWords.LanePassed(2), ToolWindowWords.LaneErrors(1));
            overview.Show(Run(1_000, 400), 10);
            Ui.Settle();
            Control chart = overview.Axis;
            using RenderTargetBitmap picture = new(new PixelSize((int)chart.Bounds.Width, (int)chart.Bounds.Height), new Vector(96, 96));
            using DrawingContext context = picture.CreateDrawingContext();
            long still = Least(chart, context, () => { });
            int stop = 0;
            long shorter = Least(chart, context, () => overview.Show(Run(1_000 + stop, 400), ++stop));
            long longer = Least(chart, context, () => overview.Show(Run(1_000_000 + stop, 400), ++stop));
            TestContext.Current.TestOutputHelper?.WriteLine($"The overview drawn again allocated {still:N0} bytes; after a stop's read {shorter:N0} for a run of a thousand moments, {longer:N0} for a million");
            Assert.True(still < 256, $"The overview drawn again with nothing new allocated {still:N0} bytes: it made its brushes, lanes or marks again");
            Assert.True(longer <= shorter + 256,
                $"The overview drawn after a stop's read allocated {longer:N0} bytes for a run of a million moments and {shorter:N0} for a thousand: it holds something per moment it draws");
        }
        finally
        {
            window.Close();
        }

        // What a drawing of the chart allocates after the change, the least of six, the change's own bytes left out.
        static long Least(Control chart, DrawingContext context, Action change)
        {
            long least = long.MaxValue;
            for (int frame = 0; frame < 7; frame++)
            {
                change();
                long before = GC.GetAllocatedBytesForCurrentThread();
                chart.Render(context);
                if (frame > 0)
                {
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                }
            }
            return least;
        }
    }

    /// <summary>A run of <paramref name="moments"/> counted in <paramref name="bins"/> stretches: a call in every third,
    /// a breakpoint passed in every fifth, an exception in every seventh.</summary>
    private static TimelineBinsResponse Run(int moments, int bins) => new(moments,
        [.. Enumerable.Range(0, bins).Select(i => i % 3 == 0 ? 1 + (i % 4) : 0)], [.. Enumerable.Range(0, bins).Select(i => i % 5 == 0 ? 1 : 0)],
        [.. Enumerable.Range(0, bins).Select(i => i % 7 == 0 ? 1 : 0)], [.. Enumerable.Range(0, bins).Select(i => i % 3 == 0 ? i + 1 : 0)], null);
}
