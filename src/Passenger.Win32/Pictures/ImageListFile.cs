using System.Buffers.Binary;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>An image list as Windows writes one to a stream, the form a project's resources keep it in: a header, its pictures in
/// rows of four in one bitmap, and what of each shows what is behind it in another of one bit a pixel.</summary>
internal static class ImageListFile
{
    private const int HeaderSize = 28, Across = 4, FileHeader = 14, InfoHeader = 40, MaskBits = 1, Row = 4, WidthAt = 18, HeightAt = 22, DepthAt = 28, ColorsAt = 46;
    private const ushort Magic = 0x4C49, Version = 0x0101, Masked = 1;

    /// <summary>The list a stream holds, or null where it holds none.</summary>
    public static ImageList? Read(ReadOnlySpan<byte> file)
    {
        const int CountAt = 4, WideAt = 10, HighAt = 12, BackAt = 14, FlagsAt = 18;
        if (file.Length < HeaderSize || BinaryPrimitives.ReadUInt16LittleEndian(file) != Magic)
        {
            return null;
        }
        (int count, int width, int height) = (Short(file, CountAt), Short(file, WideAt), Short(file, HighAt));
        ReadOnlySpan<byte> after = file[HeaderSize..];
        if (width == 0 || height == 0 || Decoded(after, out int length) is not { } pictures)
        {
            return null;
        }
        using (pictures)
        {
            using SKBitmap? hidden = (Short(file, FlagsAt) & Masked) != 0 ? Decoded(after[length..], out _) : null;
            ImageList read = new(width, height) { Back = BinaryPrimitives.ReadUInt32LittleEndian(file[BackAt..]) };
            bool sees = SeesThrough(pictures);
            for (int i = 0; i < count; i++)
            {
                read.Pictures.Add(Picture(pictures, hidden, i % Across * width, i / Across * height, width, height, sees));
            }
            return read;
        }
    }

    /// <summary>One of a bitmap's pictures, what its mask has white left out.</summary>
    private static SKBitmap Picture(SKBitmap from, SKBitmap? hidden, int left, int top, int width, int height, bool sees)
    {
        SKBitmap picture = GdiIcon.Blank(width, height);
        for (int y = 0; y < height && top + y < from.Height; y++)
        {
            for (int x = 0; x < width && left + x < from.Width; x++)
            {
                SKColor color = from.GetPixel(left + x, top + y);
                bool shown = hidden is null || left + x >= hidden.Width || top + y >= hidden.Height || hidden.GetPixel(left + x, top + y).Red == 0;
                if (shown)
                {
                    picture.SetPixel(x, y, sees ? color : color.WithAlpha(byte.MaxValue));
                }
            }
        }
        return picture;
    }

    /// <summary>Whether a bitmap's fourth byte says how solid each pixel is, which a bitmap of fewer bits, or an old one, leaves 0.</summary>
    private static bool SeesThrough(SKBitmap bitmap)
    {
        foreach (SKColor pixel in bitmap.Pixels)
        {
            if (pixel.Alpha != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A bitmap file's pixels, its lowest row first, and how many bytes of the stream it is; null for one of a kind no
    /// image list holds.</summary>
    private static SKBitmap? Decoded(ReadOnlySpan<byte> file, out int length)
    {
        const int MostPaletted = 8, Most = 16384;
        length = 0;
        if (file.Length < FileHeader + InfoHeader || file[0] != 'B' || file[1] != 'M')
        {
            return null;
        }
        (int width, int height, int bits) = (Int(file, WidthAt), Int(file, HeightAt), Short(file, DepthAt));
        if (width is <= 0 or > Most || height is <= 0 or > Most || bits is not (1 or 4 or 8 or 16 or 24 or 32))
        {
            return null;
        }
        int colors = Int(file, ColorsAt) is > 0 and <= 1 << MostPaletted and int told ? told : 1 << bits;
        int palette = FileHeader + InfoHeader;
        int pixels = palette + (bits <= MostPaletted ? colors * Row : 0);
        int stride = ((width * bits) + 31) / 32 * Row;
        length = pixels + (stride * height);
        if (file.Length < length)
        {
            return null;
        }
        SKBitmap bitmap = new(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = file.Slice(pixels + ((height - 1 - y) * stride), stride);
            for (int x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, Pixel(file[palette..], row, x, bits));
            }
        }
        return bitmap;
    }

    private static SKColor Pixel(ReadOnlySpan<byte> palette, ReadOnlySpan<byte> row, int x, int bits)
    {
        const int Byte = 8;
        switch (bits)
        {
            case 32:
                // Each color already as faint as its pixel is.
                byte solid = row[(x * 4) + 3];
                return solid == 0 ? new SKColor(row[(x * 4) + 2], row[(x * 4) + 1], row[x * 4], 0) : new SKColor(Full(row[(x * 4) + 2], solid), Full(row[(x * 4) + 1], solid), Full(row[x * 4], solid), solid);
            case 24:
                return new SKColor(row[(x * 3) + 2], row[(x * 3) + 1], row[x * 3], 0);
            case 16:
                int five = Short(row, x * 2);
                return new SKColor(Wide(five >> 10), Wide(five >> 5), Wide(five), 0);
            default:
                int each = Byte / bits;
                int at = (row[x / each] >> (Byte - bits - (x % each * bits))) & ((1 << bits) - 1);
                return new SKColor(palette[(at * Row) + 2], palette[(at * Row) + 1], palette[at * Row], 0);
        }

        static byte Full(int faint, int solid) => (byte)Math.Min(byte.MaxValue, ((faint * byte.MaxValue) + (solid / 2)) / solid);

        static byte Wide(int fifth) => (byte)(((fifth & 0x1F) << 3) | ((fifth & 0x1F) >> 2));
    }

    /// <summary>The list as Windows writes one of 32 bits a pixel.</summary>
    public static byte[] Write(ImageList list)
    {
        const ushort Bits = 32, Grow = 4;
        int count = list.Pictures.Count;
        int rows = Math.Max(1, (count + Across - 1) / Across);
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write((ushort)count);
        writer.Write((ushort)(((count / Grow) + 2) * Grow));
        writer.Write(Grow);
        writer.Write((ushort)list.Width);
        writer.Write((ushort)list.Height);
        writer.Write(list.Back);
        writer.Write((ushort)(Bits | Masked));
        writer.Write(-1L);
        Header(writer, list, rows, Bits);
        Each(list, rows, color => writer.Write(Faint(color)), () => { });
        Header(writer, list, rows, MaskBits);
        uint held = 0;
        int taken = 0;
        Each(list, rows, color =>
        {
            held = (held << 1) | (color.Alpha == 0 ? 1u : 0);
            if (++taken % Bits == 0)
            {
                writer.Write(BinaryPrimitives.ReverseEndianness(held));
            }
        }, () =>
        {
            if (taken % Bits != 0)
            {
                writer.Write(BinaryPrimitives.ReverseEndianness(held << (Bits - (taken % Bits))));
            }
            taken = 0;
        });
        return stream.ToArray();
    }

    /// <summary>Each pixel of the bitmap the list is written as, the lowest row first, and where each row ends.</summary>
    private static void Each(ImageList list, int rows, Action<SKColor> pixel, Action end)
    {
        for (int y = (rows * list.Height) - 1; y >= 0; y--)
        {
            for (int x = 0; x < Across * list.Width; x++)
            {
                int index = (y / list.Height * Across) + (x / list.Width);
                pixel(list.Holds(index) ? list.Pictures[index].GetPixel(x % list.Width, y % list.Height) : SKColor.Empty);
            }
            end();
        }
    }

    private static uint Faint(SKColor color)
    {
        return Of(color.Blue) | (Of(color.Green) << 8) | (Of(color.Red) << 16) | ((uint)color.Alpha << 24);

        uint Of(byte full) => (uint)((full * color.Alpha) + (byte.MaxValue / 2)) / byte.MaxValue;
    }

    private static void Header(BinaryWriter writer, ImageList list, int rows, ushort bits)
    {
        (int width, int height) = (Across * list.Width, rows * list.Height);
        int palette = bits == MaskBits ? 2 * Row : 0;
        writer.Write("BM"u8);
        writer.Write(FileHeader + InfoHeader + palette);
        writer.Write(0);
        writer.Write(FileHeader + InfoHeader + palette);
        writer.Write(InfoHeader);
        writer.Write(width);
        writer.Write(height);
        writer.Write((ushort)1);
        writer.Write(bits);
        writer.Write(0);
        writer.Write(((width * bits) + 31) / 32 * Row * height);
        writer.Write(0L);
        writer.Write(0L);
        if (palette > 0)
        {
            writer.Write(0);
            writer.Write(0x00FFFFFF);
        }
    }

    private static int Short(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);

    private static int Int(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
}
