using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>Icons made into pictures (Icon.ToBitmap, Bitmap.FromHicon, a handle's bitmaps) and back: how solid each pixel is then and which color it has, at a corner that shows nothing and at
/// an edge that half does.</summary>
internal static partial class IconPictures
{
    private const int Side = 16;

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint icon);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint made);

    public static void Ask()
    {
        foreach ((string name, Icon icon) in new[] { ("information", SystemIcons.Information), ("error", SystemIcons.Error), ("warning", SystemIcons.Warning), ("question", SystemIcons.Question), ("application", SystemIcons.Application) })
        {
            // Its drawing is each system's own, so what is asked is whether there is nothing in its corner and something half seen at its edge.
            using Bitmap made = icon.ToBitmap();
            Program.Tell($"{name}, to a bitmap", Edges(made));
            using Icon again = Icon.FromHandle(icon.Handle);
            using Bitmap other = again.ToBitmap();
            Program.Tell($"{name}, by its handle, to a bitmap", Edges(other));
        }
        foreach ((string name, int bits) in new[] { ("of 32 bits", 32), ("of 24 bits and a mask", 24) })
        {
            using MemoryStream file = new(Made(bits));
            using Icon icon = new(file);
            using (Bitmap made = icon.ToBitmap())
            {
                Program.Tell($"{name}, to a bitmap", Pixels(made));
            }
            using (Icon again = Icon.FromHandle(icon.Handle))
            using (Bitmap made = again.ToBitmap())
            {
                Program.Tell($"{name}, by its handle, to a bitmap", Pixels(made));
            }
            using (Bitmap made = Bitmap.FromHicon(icon.Handle))
            {
                Program.Tell($"{name}, a bitmap of its handle", Pixels(made));
            }
            using (Icon copy = new(icon, 32, 32))
            using (Bitmap made = copy.ToBitmap())
            {
                Program.Tell($"{name}, asked for larger, to a bitmap", $"{made.Width} {made.GetPixel(0, 0).ToArgb():X8}");
            }
        }
        foreach (PixelFormat format in new[] { PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb, PixelFormat.Format24bppRgb })
        {
            using Bitmap from = new(Side, Side, format);
            for (int i = 0; i < Side * Side; i++)
            {
                from.SetPixel(i % Side, i / Side, Color.FromArgb(unchecked((int)ColorAt(i % Side, i / Side))));
            }
            nint made = from.GetHicon();
            using (Icon icon = Icon.FromHandle(made))
            using (Bitmap back = icon.ToBitmap())
            {
                Program.Tell($"{format}, to an icon and back", Pixels(back));
            }
            DestroyIcon(made);
            nint bitmap = from.GetHbitmap();
            using (Bitmap back = Image.FromHbitmap(bitmap))
            {
                Program.Tell($"{format}, to a handle and back", Pixels(back));
            }
            DeleteObject(bitmap);
            bitmap = from.GetHbitmap(Color.FromArgb(0));
            using (Bitmap back = Image.FromHbitmap(bitmap))
            {
                Program.Tell($"{format}, to a handle on nothing and back", Pixels(back));
            }
            DeleteObject(bitmap);
        }
    }

    /// <summary>Four columns of each kind: unseen with a color, a quarter, a half, and solid.</summary>
    private static uint ColorAt(int x, int y) => ((uint)new[] { 0, 64, 128, 255 }[x / 4] << 24) | (y < 8 ? 0x0AC81Eu : 0xF01020u);

    private static string Pixels(Bitmap made) => $"{made.PixelFormat} {made.Width}x{made.Height} {string.Join(' ', new[] { 2, 12 }.SelectMany(y => new[] { 1, 5, 9, 13 }.Select(x => $"{made.GetPixel(x, y).ToArgb():X8}")))}";

    private static string Edges(Bitmap made)
    {
        int[] solid = [.. Enumerable.Range(0, made.Width * made.Height).Select(at => (int)made.GetPixel(at % made.Width, at / made.Width).A)];
        int first = Enumerable.Range(0, made.Width).First(x => made.GetPixel(x, made.Height / 2).A > 0);
        Color edge = made.GetPixel(first, made.Height / 2);
        return $"{made.PixelFormat} corner {made.GetPixel(0, 0).ToArgb():X8}, {(solid.Any(each => each is > 0 and < 255) ? "some half seen" : "none half seen")}, its edge {(edge.R + edge.G + edge.B > 60 ? "in its color" : "dark")}";
    }

    private static byte[] Made(int bits)
    {
        int row = Side * bits / 8, size = 40 + (row * Side) + (Side / 8 * 2 * Side);
        byte[] file = new byte[22 + size];
        (file[2], file[4], file[6], file[7], file[10], file[12]) = (1, 1, Side, Side, 1, (byte)bits);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), size);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 22);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(26), Side);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(30), Side * 2);
        (file[34], file[36]) = (1, (byte)bits);
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                // From the foot up, as such a picture lies.
                uint color = ColorAt(x, Side - 1 - y);
                int at = 62 + (y * row) + (x * bits / 8);
                (file[at], file[at + 1], file[at + 2]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16));
                if (bits == 32)
                {
                    file[at + 3] = (byte)(color >> 24);
                }
                file[62 + (row * Side) + (y * 4) + (x / 8)] |= (byte)(color >> 24 == 0 ? 0x80 >> (x % 8) : 0);
            }
        }
        return file;
    }
}
