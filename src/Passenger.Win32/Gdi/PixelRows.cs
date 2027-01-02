using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The pixels of pictures, whole rows at a time, as Windows has colors: blue, green, red and how solid, none of them thinned by that. One at a time each goes through a canvas of its
/// own, and a photo has twelve million.</summary>
internal static unsafe class PixelRows
{
    /// <summary>What is done with a row: its number and its pixels (0xAARRGGBB).</summary>
    public delegate void Row(int y, Span<uint> pixels);

    private static SKImageInfo Plain(int width, int height, SKAlphaType alpha = SKAlphaType.Unpremul) => new(width, height, SKColorType.Bgra8888, alpha);

    /// <summary>Looks at every row of a picture.</summary>
    public static void Read(SKBitmap picture, Row row) => Each(picture, row, writes: false);

    /// <summary>Changes the rows of a picture, each handed over as it is.</summary>
    public static void Change(SKBitmap picture, Row row) => Each(picture, row, writes: true);

    /// <summary>Writes the rows of a picture, or those from one on up to another, each handed over as nothing.</summary>
    public static void Fill(SKBitmap picture, Row row, int from = 0, int to = int.MaxValue)
    {
        uint[] pixels = new uint[picture.Width];
        for (int y = Math.Max(0, from); y < Math.Min(to, picture.Height); y++)
        {
            Array.Clear(pixels);
            row(y, pixels);
            fixed (uint* given = pixels)
            {
                Write(picture, 0, y, Plain(picture.Width, 1), (nint)given, picture.Width * sizeof(uint));
            }
        }
    }

    private static void Each(SKBitmap picture, Row row, bool writes)
    {
        uint[] pixels = new uint[picture.Width];
        using SKPixmap held = picture.PeekPixels();
        fixed (uint* given = pixels)
        {
            for (int y = 0; y < picture.Height; y++)
            {
                held.ReadPixels(Plain(picture.Width, 1), (nint)given, picture.Width * sizeof(uint), 0, y);
                row(y, pixels);
                if (writes)
                {
                    Write(picture, 0, y, Plain(picture.Width, 1), (nint)given, picture.Width * sizeof(uint));
                }
            }
        }
    }

    /// <summary>A part of a picture from rows of a program's own, of 32 bits a pixel, or of 24. Where they don't say how solid a pixel is it is, whatever a program left in the byte for that.</summary>
    public static void Take(SKBitmap into, SKRectI part, int bytes, SKAlphaType alpha, byte* scan, int stride)
    {
        const int Whole = 4;
        if (bytes == Whole && alpha != SKAlphaType.Opaque)
        {
            Write(into, part.Left, part.Top, Plain(part.Width, part.Height, alpha), (nint)scan, stride);
            return;
        }
        uint[] pixels = new uint[part.Width];
        fixed (uint* given = pixels)
        {
            for (int y = 0; y < part.Height; y++)
            {
                byte* at = scan + ((nint)y * stride);
                for (int x = 0; x < part.Width; x++, at += bytes)
                {
                    given[x] = 0xFF000000 | ((uint)at[2] << 16) | ((uint)at[1] << 8) | at[0];
                }
                Write(into, part.Left, part.Top + y, Plain(part.Width, 1), (nint)given, part.Width * sizeof(uint));
            }
        }
    }

    /// <summary>The same the other way.</summary>
    public static void Give(SKBitmap from, SKRectI part, int bytes, SKAlphaType alpha, byte* scan, int stride)
    {
        const int Whole = 4;
        using SKPixmap held = from.PeekPixels();
        if (bytes == Whole && stride > 0)
        {
            held.ReadPixels(Plain(part.Width, part.Height, alpha), (nint)scan, stride, part.Left, part.Top);
            return;
        }
        uint[] pixels = new uint[part.Width];
        fixed (uint* given = pixels)
        {
            for (int y = 0; y < part.Height; y++)
            {
                held.ReadPixels(Plain(part.Width, 1, alpha), (nint)given, part.Width * sizeof(uint), part.Left, part.Top + y);
                byte* at = scan + ((nint)y * stride);
                for (int x = 0; x < part.Width; x++, at += bytes)
                {
                    uint color = given[x];
                    (at[0], at[1], at[2]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16));
                    if (bytes == Whole)
                    {
                        at[3] = (byte)(color >> 24);
                    }
                }
            }
        }
    }

    /// <summary>The pixels of a part of a picture, one row after another; nothing where that goes on past it.</summary>
    public static uint[] Part(SKBitmap from, int left, int top, int width, int height)
    {
        uint[] pixels = new uint[width * height];
        (int across, int down) = (Math.Min(width, from.Width - left), Math.Min(height, from.Height - top));
        if (across > 0 && down > 0)
        {
            using SKPixmap held = from.PeekPixels();
            fixed (uint* given = pixels)
            {
                held.ReadPixels(Plain(across, down), (nint)given, width * sizeof(uint), left, top);
            }
        }
        return pixels;
    }

    /// <summary>One pixel of a program that sets them one by one.</summary>
    public static void Set(SKBitmap picture, int x, int y, SKColor color)
    {
        uint pixel = (uint)color;
        Write(picture, x, y, Plain(1, 1), (nint)(&pixel), sizeof(uint));
    }

    /// <summary>A picture turned by quarters, and then mirrored across.</summary>
    public static SKBitmap Turned(SKBitmap from, int quarters, bool mirrored)
    {
        bool upright = quarters % 2 == 0;
        using SKBitmap plain = new(Plain(from.Width, from.Height, from.AlphaType));
        using (SKPixmap held = from.PeekPixels())
        {
            held.ReadPixels(plain.Info, plain.GetPixels(), plain.RowBytes, 0, 0);
        }
        (int width, int height) = upright ? (from.Width, from.Height) : (from.Height, from.Width);
        SKBitmap turned = new(Plain(width, height, from.AlphaType));
        uint* source = (uint*)plain.GetPixels(), into = (uint*)turned.GetPixels();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int across = mirrored ? width - 1 - x : x;
                (int fromX, int fromY) = quarters switch { 1 => (y, from.Height - 1 - across), 2 => (from.Width - 1 - across, from.Height - 1 - y), 3 => (from.Width - 1 - y, across), _ => (across, y) };
                into[(y * width) + x] = source[(fromY * from.Width) + fromX];
            }
        }
        return turned;
    }

    private static void Write(SKBitmap into, int x, int y, SKImageInfo given, nint rows, int stride)
    {
        if (stride < 0)
        {
            // The rows of a picture from its foot up.
            for (int each = 0; each < given.Height; each++)
            {
                Write(into, x, y + each, given.WithSize(given.Width, 1), rows + ((nint)each * stride), given.Width * sizeof(uint));
            }
            return;
        }
        using SKPixmap held = new(given, rows, stride);
        held.ReadPixels(into.Info.WithSize(given.Width, given.Height), into.GetAddress(x, y), into.RowBytes, 0, 0);
        into.NotifyPixelsChanged();
    }
}
