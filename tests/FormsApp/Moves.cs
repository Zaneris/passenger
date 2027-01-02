using System.Drawing;
using System.Windows.Forms;

namespace FormsApp;

/// <summary>A GIF of two frames, red and green, in a picture box: says once both were painted, and, hidden, whether it stands still.</summary>
internal static class Moves
{
    private static PictureBox? box;
    private static readonly HashSet<int> Painted = [];

    private static readonly byte[] File =
    [
        .. "GIF89a"u8, 2, 0, 2, 0, 0x80, 0, 0, 255, 0, 0, 0, 255, 0,
        0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, 0, 0, 0,
        0x21, 0xF9, 4, 4, 5, 0, 0, 0, 0x2C, 0, 0, 0, 0, 2, 0, 2, 0, 0, 2, 3, 0x04, 0x08, 0x14, 0,
        0x21, 0xF9, 4, 4, 5, 0, 0, 0, 0x2C, 0, 0, 0, 0, 2, 0, 2, 0, 0, 2, 3, 0x4C, 0x98, 0x14, 0,
        0x3B,
    ];

    public static Form Made()
    {
        Form form = new() { Text = "Moves", ClientSize = new Size(120, 90) };
        box = new PictureBox { Image = Image.FromStream(new MemoryStream(File)), SizeMode = PictureBoxSizeMode.StretchImage, Dock = DockStyle.Fill };
        box.Paint += (_, _) =>
        {
            if (Painted.Add(Shown()) && Painted.Count == 2)
            {
                Program.Say("moves from red to green");
            }
        };
        form.Controls.Add(box);
        return form;
    }

    private static int Shown() => ((Bitmap)box!.Image!).GetPixel(0, 0).ToArgb();

    public static void Hides()
    {
        box!.Visible = false;
        HashSet<int> seen = [];
        System.Windows.Forms.Timer looks = new() { Interval = 40 };
        int times = 0;
        looks.Tick += (_, _) =>
        {
            seen.Add(Shown());
            if (++times == 20)
            {
                looks.Dispose();
                Program.Say(seen.Count == 1 ? "stands still hidden" : "moves hidden");
            }
        };
        looks.Start();
    }
}
