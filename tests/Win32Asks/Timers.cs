namespace Win32Asks;

/// <summary>Timers of one thread beside each other.</summary>
internal static class Timers
{
    /// <summary>Timers beside one whose program works longer than its own time, each started first once: whether the others get their turn.</summary>
    public static void Ask()
    {
        const int Quick = 10, Slow = 50, Works = 40, Lasts = 2500;
        foreach (bool isFirst in new[] { true, false })
        {
            using System.Windows.Forms.Timer quick = new() { Interval = Quick }, slow = new() { Interval = Slow }, slower = new() { Interval = Slow * 2 };
            (int quicks, int slows, int slowers) = (0, 0, 0);
            long began = Environment.TickCount64;
            quick.Tick += (_, _) =>
            {
                quicks++;
                Thread.Sleep(Works);
                quick.Enabled = Environment.TickCount64 - began < Lasts;
            };
            slow.Tick += (_, _) => slows++;
            slower.Tick += (_, _) => slowers++;
            System.Windows.Forms.Timer[] all = isFirst ? [quick, slow, slower] : [slow, slower, quick];
            Array.ForEach(all, each => each.Start());
            while (quick.Enabled)
            {
                Application.DoEvents();
            }
            Array.ForEach(all, each => each.Stop());
            Program.Tell($"timers, the busy one started {(isFirst ? "first" : "last")}", $"it ticks {quicks > 5}, the slower {slows > 1}, the slowest {slowers > 1}");
        }
    }
}
