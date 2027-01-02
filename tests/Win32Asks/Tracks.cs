using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Track bars of a range as long as a film in milliseconds, and of the longest there is: where the thumb and the ticks stand, how many there are and how far a page goes.</summary>
internal static class Tracks
{
    private const uint GetPage = 0x416, GetThumb = 0x419, GetTicks = 0x410, GetTickAt = 0x40F, GetTick = 0x403;

    public static unsafe void Ask()
    {
        using Form form = new() { ClientSize = new Size(460, 120), StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) };
        form.Show();
        foreach ((int least, int most, int every) in new[] { (0, 10, 1), (0, 1000, 7), (0, 7_200_000, 600_000), (-5, 7_200_000, 999_983), (0, int.MaxValue, 300_000_000), (int.MinValue, int.MaxValue, 900_000_000), (-2_000_000_000, 2_000_000_000, 500_000_000) })
        {
            using TrackBar track = new() { AutoSize = false, Bounds = new Rectangle(10, 10, 417, 45), Minimum = least, Maximum = most, TickFrequency = every };
            form.Controls.Add(track);
            List<string> thumbs = [];
            foreach (int at in new[] { 0, 1, 3, 5, 9, 10 })
            {
                track.Value = (int)(least + (((long)most - least) * at / 10));
                RECT thumb;
                SendMessageW(track.Handle, GetThumb, 0, (nint)(&thumb));
                thumbs.Add($"{thumb.Left}-{thumb.Right}");
            }
            nint count = SendMessageW(track.Handle, GetTicks, 0, 0);
            Program.Tell($"{least} to {most} by {every}", $"{string.Join(' ', thumbs)}, {count} ticks at {string.Join(' ', Enumerable.Range(0, 4).Select(tick => SendMessageW(track.Handle, GetTickAt, tick, 0)))}, a page of {SendMessageW(track.Handle, GetPage, 0, 0)}, the third is {SendMessageW(track.Handle, GetTick, 2, 0)}");
            form.Controls.Remove(track);
        }
    }
}
