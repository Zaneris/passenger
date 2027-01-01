using System.Drawing.Imaging;

namespace Win32Asks;

/// <summary>The color a pixel has that shows nothing: after each way a picture comes by one, as the program reads it and as a file has it that knows no such pixels.</summary>
internal static class Unseen
{
    private static readonly (string Name, ImageFormat Format)[] Formats = [("JPEG", ImageFormat.Jpeg), ("BMP", ImageFormat.Bmp), ("GIF", ImageFormat.Gif), ("PNG", ImageFormat.Png)];

    public static void Ask()
    {
        Color[] clears = [Color.Transparent, Color.Empty, Color.FromArgb(0, 10, 200, 30), Color.FromArgb(1, 10, 200, 30), Color.FromArgb(128, 10, 200, 30)];
        Tell("made and left", () => new Bitmap(16, 16));
        foreach (Color clear in clears)
        {
            Tell($"cleared to {clear.ToArgb():X8}", () => Drawn(g => g.Clear(clear)));
        }
        foreach (Color clear in clears[..3])
        {
            Tell($"a file's pixels of {clear.ToArgb():X8}", () => Read(Set(clear)));
            Tell($"pixels set to {clear.ToArgb():X8}", () => Set(clear));
            Tell($"written by its bits to {clear.ToArgb():X8}", () => ByBits(clear.ToArgb(), PixelFormat.Format32bppArgb));
        }
        Tell("cleared to white, then a part to nothing", () => Drawn(g =>
        {
            g.Clear(Color.White);
            g.SetClip(new Rectangle(0, 0, 8, 16));
            g.Clear(Color.Transparent);
        }));
        Tell("cleared to nothing, then a red part drawn", () => Drawn(g =>
        {
            g.Clear(Color.Transparent);
            g.FillRectangle(Brushes.Red, 8, 0, 8, 16);
        }));
        Tell("nothing drawn over nothing", () => Drawn(g => g.FillRectangle(Brushes.Transparent, 0, 0, 16, 16)));
        Tell("nothing put in the place of red", () => Drawn(g =>
        {
            g.Clear(Color.Red);
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.FillRectangle(Brushes.Transparent, 0, 0, 8, 16);
        }));
        Tell("a color made to let through", () =>
        {
            Bitmap made = Drawn(g => g.Clear(Color.Lime));
            made.MakeTransparent(Color.Lime);
            return made;
        });
        using Bitmap white = Set(Color.Transparent);
        Tell("one drawn on another that was left", () => Drawn(g => g.DrawImage(white, 0, 0, 16, 16)));
        Tell("its copy", () => new Bitmap(white));
        Tell("its copy at another size", () => new Bitmap(white, 32, 32));
        Tell("its clone", () => (Bitmap)white.Clone());
        Tell("a part of it", () => white.Clone(new Rectangle(0, 0, 16, 16), PixelFormat.Format32bppArgb));
        Tell("its clone in 24 bits", () => white.Clone(new Rectangle(0, 0, 16, 16), PixelFormat.Format24bppRgb));
        Tell("it turned", () =>
        {
            Bitmap turned = (Bitmap)white.Clone();
            turned.RotateFlip(RotateFlipType.Rotate90FlipNone);
            return turned;
        });
        Tell("an icon's", () => SystemIcons.Information.ToBitmap());
    }

    private static void Tell(string how, Func<Bitmap> makes)
    {
        using Bitmap made = makes();
        BitmapData bits = made.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int held = System.Runtime.InteropServices.Marshal.ReadInt32(bits.Scan0);
        made.UnlockBits(bits);
        List<string> told = [$"reads {made.GetPixel(0, 0).ToArgb():X8}", $"its bits {held:X8}"];
        foreach ((string name, ImageFormat format) in Formats)
        {
            using MemoryStream file = new();
            made.Save(file, format);
            using Bitmap back = new(file);
            told.Add($"{name} {Near(back.GetPixel(2, 2))}");
        }
        Program.Tell(how, string.Join(", ", told));
    }

    /// <summary>A color as a JPEG may have it a little otherwise: each part by what it is nearest to.</summary>
    private static string Near(Color color) => $"{color.A} {string.Join('-', new[] { color.R, color.G, color.B }.Select(part => ((part + 16) / 32 * 32).ToString(System.Globalization.CultureInfo.InvariantCulture)))}";

    private static Bitmap Drawn(Action<Graphics> does)
    {
        Bitmap made = new(16, 16);
        using Graphics graphics = Graphics.FromImage(made);
        does(graphics);
        return made;
    }

    private static Bitmap Set(Color color)
    {
        Bitmap made = new(16, 16);
        for (int at = 0; at < 256; at++)
        {
            made.SetPixel(at % 16, at / 16, color);
        }
        return made;
    }

    private static Bitmap Read(Bitmap picture)
    {
        MemoryStream file = new();
        picture.Save(file, ImageFormat.Png);
        picture.Dispose();
        return new Bitmap(file);
    }

    private static Bitmap ByBits(int color, PixelFormat format)
    {
        Bitmap made = new(16, 16, format);
        BitmapData bits = made.LockBits(new Rectangle(0, 0, 16, 16), ImageLockMode.WriteOnly, format);
        for (int at = 0; at < 256; at++)
        {
            System.Runtime.InteropServices.Marshal.WriteInt32(bits.Scan0, at * 4, color);
        }
        made.UnlockBits(bits);
        return made;
    }
}
