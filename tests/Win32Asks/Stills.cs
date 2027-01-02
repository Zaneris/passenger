using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>A window held still while it is changed (LockWindowUpdate), and a hole cut with FillRegion.</summary>
internal static class Stills
{
    public static void Ask()
    {
        Locks();
        Holes();
    }

    private static void Locks()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(100, 100), ClientSize = new Size(300, 200) };
        Panel panel = new() { Bounds = new Rectangle(10, 10, 200, 150) };
        Label seen = new() { Text = "Seen", Bounds = new Rectangle(10, 10, 80, 20) }, hidden = new() { Text = "Hidden", Bounds = new Rectangle(10, 40, 80, 20), Visible = false };
        int painted = 0;
        seen.Paint += (_, _) => painted++;
        panel.Controls.AddRange([seen, hidden]);
        form.Controls.Add(panel);
        form.Show();
        Pump();
        foreach ((string name, Control held) in new (string, Control)[] { ("seen", seen), ("hidden", hidden), ("a holder", panel), ("a form", form) })
        {
            nint window = held.Handle;
            int locked = LockWindowUpdate(window), twice = LockWindowUpdate(seen.Handle);
            string during = Stands();
            painted = 0;
            seen.Invalidate();
            seen.Update();
            Pump();
            int drawn = painted;
            int let = LockWindowUpdate(0);
            Pump();
            Program.Tell($"held still: {name}", $"{locked} {twice}, while it is {during}, painted {(drawn > 0 ? "yes" : "no")}, let go {let}, then {Stands()}, painted {(painted > drawn ? "yes" : "no")}");
        }
        LockWindowUpdate(seen.Handle);
        seen.Hide();
        LockWindowUpdate(0);
        Program.Tell("hidden while it is held still", Stands());
        LockWindowUpdate(seen.Handle);
        seen.Show();
        string shown = Stands();
        LockWindowUpdate(0);
        Program.Tell("shown while it is held still", $"{shown}, then {Stands()}");

        string Stands() => string.Join(' ', new Control[] { form, panel, seen, hidden }.Select(each => Native.IsWindowVisible(each.Handle)));
    }

    private static void Holes()
    {
        foreach (CompositingMode mode in new[] { CompositingMode.SourceOver, CompositingMode.SourceCopy })
        {
            foreach (Color color in new[] { Color.Transparent, Color.FromArgb(128, 255, 0, 0) })
            {
                using Bitmap on = new(20, 10);
                using Graphics g = Graphics.FromImage(on);
                g.Clear(Color.Blue);
                g.CompositingMode = mode;
                using Region region = new(new Rectangle(5, 2, 8, 5));
                region.Exclude(new Rectangle(8, 2, 2, 5));
                using SolidBrush brush = new(color);
                g.FillRegion(brush, region);
                Program.Tell($"a region filled with {color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2} by {mode}", string.Join(' ', new[] { 4, 6, 8, 11, 14 }.Select(x => $"{on.GetPixel(x, 4).ToArgb():X8}")));
            }
        }
    }

    private static void Pump()
    {
        for (int i = 0; i < 5; i++)
        {
            Application.DoEvents();
        }
    }

    [DllImport("user32.dll")]
    private static extern int LockWindowUpdate(nint window);
}
