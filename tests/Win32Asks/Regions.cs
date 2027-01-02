using System.Drawing.Drawing2D;
using System.Globalization;

namespace Win32Asks;

/// <summary>Regions and clips of a Graphics that draws sized, moved and turned: what lies in one, and what a clip is once it was read and put back.</summary>
internal static class Regions
{
    public static void Ask()
    {
        foreach ((string name, Action<Graphics> sets) in new (string, Action<Graphics>)[]
                 {
                     ("as it is", _ => { }), ("moved", g => g.TranslateTransform(30, 20)), ("twice as large", g => g.ScaleTransform(2, 2)), ("moved and twice as large", g => { g.TranslateTransform(30, 20); g.ScaleTransform(2, 2); }),
                     ("larger by a part and moved", g => { g.ScaleTransform(1.5f, 1.25f); g.TranslateTransform(-7, 9); }), ("smaller and moved", g => { g.TranslateTransform(40, 30); g.ScaleTransform(0.5f, 0.5f); }),
                     ("turned", g => { g.TranslateTransform(100, 20); g.RotateTransform(90); }),
                 })
        {
            using Bitmap on = new(200, 160);
            using Graphics g = Graphics.FromImage(on);
            sets(g);
            using Region region = new(new Rectangle(10, 10, 40, 30));
            region.Exclude(new Rectangle(20, 15, 10, 10));
            Point[] points = [new(9, 9), new(10, 10), new(12, 12), new(25, 20), new(31, 20), new(49, 39), new(50, 40), new(60, 50), new(90, 70), new(110, 90)];
            Program.Tell($"what lies in a region, {name}", $"{string.Concat(points.Select(point => region.IsVisible(point, g) ? '1' : '0'))} {string.Concat(points.Select(point => region.IsVisible(new Rectangle(point.X, point.Y, 4, 4), g) ? '1' : '0'))} bounds {Shown(region.GetBounds(g))}");
            g.SetClip(new Rectangle(10, 10, 40, 30));
            g.ExcludeClip(new Rectangle(20, 15, 10, 10));
            List<string> rounds = [];
            for (int round = 0; round < 3; round++)
            {
                using Region clip = g.Clip;
                rounds.Add($"{Shown(g.ClipBounds)} {Shown(clip.GetBounds(g))} {string.Concat(points.Select(point => g.IsVisible(point) ? '1' : '0'))}");
                g.Clip = clip;
            }
            Program.Tell($"a clip put back, {name}", string.Join(" | ", rounds));
            g.ResetTransform();
            g.Clear(Color.Red);
            g.ResetClip();
            Program.Tell($"a clip put back and drawn in, {name}", Filled(on));
        }
    }

    private static string Shown(RectangleF at) => string.Create(CultureInfo.InvariantCulture, $"{at.X:0.#},{at.Y:0.#} {at.Width:0.#}x{at.Height:0.#}");

    /// <summary>Where what was drawn lies, and how many pixels of it there are.</summary>
    private static string Filled(Bitmap on)
    {
        (int left, int top, int right, int bottom, int count) = (on.Width, on.Height, 0, 0, 0);
        for (int y = 0; y < on.Height; y++)
        {
            for (int x = 0; x < on.Width; x++)
            {
                if (on.GetPixel(x, y).A > 0)
                {
                    (left, top, right, bottom, count) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1), count + 1);
                }
            }
        }
        return $"{left},{top} to {right},{bottom}: {count}";
    }
}
