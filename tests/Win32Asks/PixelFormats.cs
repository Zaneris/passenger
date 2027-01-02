using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>A picture's pixels handed over and taken in each format: its own and every other, whole and in part, from the top down and from the foot up, and with what a program leaves in bytes
/// nobody uses.</summary>
internal static class PixelFormats
{
    private const int Width = 5, Height = 3;

    private static readonly PixelFormat[] All =
    [
        PixelFormat.Format1bppIndexed, PixelFormat.Format4bppIndexed, PixelFormat.Format8bppIndexed, PixelFormat.Format16bppGrayScale, PixelFormat.Format16bppRgb555, PixelFormat.Format16bppRgb565,
        PixelFormat.Format16bppArgb1555, PixelFormat.Format24bppRgb, PixelFormat.Format32bppRgb, PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format48bppRgb,
        PixelFormat.Format64bppArgb, PixelFormat.Format64bppPArgb,
    ];

    /// <summary>What the picture read from has: what is solid, half so, nearly nothing and nothing at all.</summary>
    private static readonly Color[] Row = [Color.Red, Color.FromArgb(128, 10, 200, 30), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(200, 100, 50), Color.FromArgb(3, 40, 250, 130)];

    public static void Ask()
    {
        foreach (PixelFormat own in All.Append(PixelFormat.Undefined).Append(PixelFormat.Indexed))
        {
            Program.Tell($"made as {Short(own)}", Tried(() =>
            {
                using Bitmap made = new(Width, Height, own);
                return $"{Short(made.PixelFormat)}, {Tried(() => $"{made.Palette.Entries.Length}")} colors, its pixel {Tried(() => Hex(made.GetPixel(0, 0)))}, drawn on {Tried(() => DrawnOn(made))}, one set {Tried(() => SetOne(made))}";
            }));
            foreach (PixelFormat format in All)
            {
                Program.Tell($"{Short(own)} read as {Short(format)}", Tried(() => Read(own, format, new Rectangle(0, 0, Width, 1))));
                Program.Tell($"{Short(own)} written as {Short(format)}", Tried(() => Written(own, format, ImageLockMode.WriteOnly, new Rectangle(0, 0, Width, Height))));
            }
        }
        foreach (PixelFormat format in All)
        {
            Rectangle part = new(1, 1, 3, 2);
            foreach (PixelFormat own in new[] { format, PixelFormat.Format32bppArgb }.Distinct())
            {
                string of = $"{Short(own)}, a part of it,";
                Program.Tell($"{of} read as {Short(format)}", Tried(() => Read(own, format, part)));
                Program.Tell($"{of} written as {Short(format)}", Tried(() => Written(own, format, ImageLockMode.WriteOnly, part)));
                Program.Tell($"{of} read and written as {Short(format)}", Tried(() => Written(own, format, ImageLockMode.ReadWrite, part)));
                Program.Tell($"{Short(own)} read as {Short(format)} into the program's own rows from the foot up", Tried(() => Own(own, format, ImageLockMode.ReadOnly)));
                Program.Tell($"{Short(own)} written as {Short(format)} from the program's own rows from the foot up", Tried(() => Own(own, format, ImageLockMode.WriteOnly)));
            }
            Program.Tell($"made of the program's rows as {Short(format)}", Tried(() => OverRows(format, footUp: false)));
            Program.Tell($"made of the program's rows as {Short(format)}, from the foot up", Tried(() => OverRows(format, footUp: true)));
        }
        AskRefused();
        AskPalettes();
    }

    /// <summary>The colors an indexed picture has by itself, those one is made in of a picture of many, and what becomes of it where the program changes them.</summary>
    private static void AskPalettes()
    {
        foreach (PixelFormat format in All[..3])
        {
            using Bitmap made = new(Width, Height, format), from = Graded(), clone = from.Clone(new Rectangle(0, 0, 32, 16), format);
            Program.Tell($"the colors of {Short(format)}", Colors(made.Palette));
            Program.Tell($"the colors of one cloned to {Short(format)}", Colors(clone.Palette));
            BitmapData held = clone.LockBits(new Rectangle(0, 0, 32, 16), ImageLockMode.ReadOnly, format);
            string rows = Bytes(held.Scan0, held.Stride, 32, 16, format);
            clone.UnlockBits(held);
            Program.Tell($"many colors cloned to {Short(format)}", rows);
            ColorPalette changed = clone.Palette;
            changed.Entries[0] = Color.FromArgb(10, 1, 2, 3);
            changed.Entries[1] = Color.Red;
            clone.Palette = changed;
            Program.Tell($"its colors changed, {Short(format)}", $"{Hex(clone.Palette.Entries[0])} {Hex(clone.Palette.Entries[1])}, {Pixels(clone, 8, 1)}");
        }
        foreach (PixelFormat format in All[3..])
        {
            Program.Tell($"many colors cloned to {Short(format)}", Tried(() =>
            {
                using Bitmap from = Graded(), clone = from.Clone(new Rectangle(0, 0, 32, 16), format);
                return Pixels(clone, 32, 2);
            }));
        }
    }

    private static string Colors(ColorPalette palette) => $"flags {palette.Flags}: {string.Join(' ', palette.Entries.Select(Hex))}";

    private static string Pixels(Bitmap made, int width, int height) => string.Join(" / ", Enumerable.Range(0, height).Select(y => string.Join(' ', Enumerable.Range(0, width).Select(x => Hex(made.GetPixel(x, y))))));

    /// <summary>Many colors, from one to the next by little, each row less solid than the one above.</summary>
    private static Bitmap Graded()
    {
        Bitmap made = new(32, 16, PixelFormat.Format32bppArgb);
        for (int at = 0; at < 32 * 16; at++)
        {
            made.SetPixel(at % 32, at / 32, Color.FromArgb(255 - (at / 32 * 17), at % 32 * 8, at / 2 % 256, 255 - (at % 32 * 5)));
        }
        return made;
    }

    private static void AskRefused()
    {
        using Bitmap made = new(Width, Height);
        foreach (Rectangle part in new[] { new Rectangle(0, 0, 0, 0), new Rectangle(-1, 0, 2, 2), new Rectangle(0, 0, Width + 1, 1), new Rectangle(2, 2, 0, 1), new Rectangle(4, 2, 1, 1) })
        {
            Program.Tell($"a part at {part.X},{part.Y} of {part.Width} by {part.Height}", Tried(() =>
            {
                BitmapData held = made.LockBits(part, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                made.UnlockBits(held);
                return $"{held.Width} by {held.Height}, {held.Stride} a row";
            }));
        }
        foreach (int format in new[] { 0, 1, 0x30000, 0x200000, 137216, 12345 })
        {
            Program.Tell($"read as no format, {format.ToString("X", CultureInfo.InvariantCulture)}", Tried(() => Read(PixelFormat.Format32bppArgb, (PixelFormat)format, new Rectangle(0, 0, Width, 1))));
        }
        Program.Tell("held twice, and drawn on while held", Tried(() =>
        {
            BitmapData held = made.LockBits(new Rectangle(0, 0, 2, 2), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            string twice = Tried(() => $"{made.LockBits(new Rectangle(2, 2, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb).Width}"), drawn = Tried(() => DrawnOn(made)), pixel = Tried(() => Hex(made.GetPixel(0, 0)));
            made.UnlockBits(held);
            return $"{twice}; {drawn}; {pixel}; given back again {Tried(() =>
            {
                made.UnlockBits(held);
                return "fine";
            })}";
        }));
    }

    private static string DrawnOn(Bitmap made)
    {
        using Graphics graphics = Graphics.FromImage(made);
        return "fine";
    }

    private static string SetOne(Bitmap made)
    {
        made.SetPixel(1, 1, Color.FromArgb(128, 200, 100, 50));
        return Hex(made.GetPixel(1, 1));
    }

    /// <summary>A picture of a format with the same few colors in each row, as that format has them.</summary>
    private static Bitmap Made(PixelFormat own)
    {
        using Bitmap first = new(Width, Height, PixelFormat.Format32bppArgb);
        for (int at = 0; at < Width * Height; at++)
        {
            first.SetPixel(at % Width, at / Width, Row[at % Width]);
        }
        return own == PixelFormat.Format32bppArgb ? (Bitmap)first.Clone() : first.Clone(new Rectangle(0, 0, Width, Height), own);
    }

    private static string Read(PixelFormat own, PixelFormat format, Rectangle part)
    {
        using Bitmap made = Made(own);
        BitmapData held = made.LockBits(part, ImageLockMode.ReadOnly, format);
        string told = $"{held.Stride}/{Short(held.PixelFormat)}: {Bytes(held.Scan0, held.Stride, held.Width, held.Height, format)}";
        made.UnlockBits(held);
        return told;
    }

    private static string Bytes(nint at, int stride, int width, int height, PixelFormat format)
    {
        byte[] row = new byte[((width * Image.GetPixelFormatSize(format)) + 7) / 8];
        List<string> rows = [];
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(at + (y * stride), row, 0, row.Length);
            rows.Add(Convert.ToHexString(row));
        }
        return string.Join(' ', rows);
    }

    /// <summary>What is written: bytes of their own in each pixel, and none in those of a format nobody uses.</summary>
    private static byte[] Fill(int width, PixelFormat format, int y)
    {
        byte[] row = new byte[((width * Image.GetPixelFormatSize(format)) + 7) / 8];
        for (int at = 0; at < row.Length; at++)
        {
            row[at] = (byte)((at * 37) + (y * 11) + 20);
        }
        for (int at = 3; format == PixelFormat.Format32bppRgb && at < row.Length; at += 4)
        {
            row[at] = 0;
        }
        return row;
    }

    private static void Put(nint at, int stride, int width, int height, PixelFormat format)
    {
        for (int y = 0; y < height; y++)
        {
            byte[] row = Fill(width, format, y);
            Marshal.Copy(row, 0, at + (y * stride), row.Length);
        }
    }

    private static string Written(PixelFormat own, PixelFormat format, ImageLockMode how, Rectangle part)
    {
        using Bitmap made = Made(own);
        BitmapData held = made.LockBits(part, how, format);
        Put(held.Scan0, held.Stride, held.Width, how == ImageLockMode.ReadWrite ? 1 : held.Height, format);
        made.UnlockBits(held);
        return Pixels(made);
    }

    private static string Own(PixelFormat own, PixelFormat format, ImageLockMode how)
    {
        const int Stride = 48;
        using Bitmap made = Made(own);
        nint rows = Marshal.AllocHGlobal(Stride * Height);
        try
        {
            Marshal.Copy(new byte[Stride * Height], 0, rows, Stride * Height);
            nint last = rows + (Stride * (Height - 1));
            Put(last, -Stride, Width, Height, format);
            BitmapData given = new() { Width = Width, Height = Height, Stride = -Stride, Scan0 = last, PixelFormat = format };
            BitmapData held = made.LockBits(new Rectangle(0, 0, Width, Height), how | ImageLockMode.UserInputBuffer, format, given);
            string told = how == ImageLockMode.ReadOnly ? $"{held.Stride}: {Bytes(held.Scan0, held.Stride, Width, 1, format)}" : string.Empty;
            made.UnlockBits(held);
            return how == ImageLockMode.ReadOnly ? told : Pixels(made);
        }
        finally
        {
            Marshal.FreeHGlobal(rows);
        }
    }

    /// <summary>A picture of memory of the program's, which writes there again once it is made.</summary>
    private static string OverRows(PixelFormat format, bool footUp)
    {
        const int Stride = 48;
        nint rows = Marshal.AllocHGlobal(Stride * Height);
        try
        {
            Marshal.Copy(new byte[Stride * Height], 0, rows, Stride * Height);
            (nint first, int step) = footUp ? (rows + (Stride * (Height - 1)), -Stride) : (rows, Stride);
            Put(first, step, Width, Height, format);
            using Bitmap made = new(Width, Height, step, format, first);
            string had = Pixels(made);
            Marshal.WriteInt32(first, 0x00FFFFFF);
            return $"{had}; written to after {Hex(made.GetPixel(0, 0))}";
        }
        finally
        {
            Marshal.FreeHGlobal(rows);
        }
    }

    private static string Pixels(Bitmap made) => Pixels(made, Width, Height);

    private static string Hex(Color color) => color.ToArgb().ToString("X8", CultureInfo.InvariantCulture);

    private static string Short(PixelFormat format) => format.ToString().Replace("Format", string.Empty, StringComparison.Ordinal);

    private static string Tried(Func<string> does)
    {
        try
        {
            return does();
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or InvalidOperationException or NotImplementedException or OutOfMemoryException)
        {
            return $"{e.GetType().Name} {e.Message}";
        }
    }
}
