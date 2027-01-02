using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's bitmaps: made, and their rows read out.</summary>
[Answers]
internal static unsafe class Bitmaps
{
    public static nint CreateCompatibleBitmap(nint context, int width, int height) =>
        DeviceContext.Of(context) is not { } held ? 0 : width == 0 || height == 0 ? Stock.Bitmap : Handles.Add(new GdiBitmap(Surface.Of(width, height, held.Surface.Scale, opaque: true)));

    /// <summary>A bitmap of the program's own rows, each a whole number of 16 bits long: one bit a pixel (1 white), or 32.</summary>
    public static nint CreateBitmap(int width, int height, uint planes, uint bits, byte* from)
    {
        Surface surface = Surface.Of(width, height, 1, opaque: true);
        if (from != null)
        {
            int stride = ((width * (int)bits) + 15) / 16 * 2;
            uint* monochrome = stackalloc uint[] { 0x000000, 0xFFFFFF };
            if (bits is not (1 or 32))
            {
                Failures.Tell($"CreateBitmap does not read {bits} bits a pixel");
                return 0;
            }
            PixelRows.Fill(surface.Bitmap, (y, pixels) =>
            {
                for (int x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = Dib.At(from + (y * stride), x, (int)bits, monochrome) | 0xFF000000;
                }
            });
        }
        return Handles.Add(new GdiBitmap(surface) { BitCount = (int)bits });
    }

    /// <summary>A bitmap whose bits the program reads and writes where they lie, which its drawing writes too at 32 bits a pixel.
    /// Where it does not ask where they lie, nobody reads them: it is drawn at the scale of what it is made for.</summary>
    public static nint CreateDIBSection(nint context, BitmapHeader* header, uint usage, nint* bits, nint section, uint offset)
    {
        (int width, int height) = (header->Width, Math.Abs(header->Height));
        if (width <= 0 || height == 0)
        {
            return 0;
        }
        if (bits == null)
        {
            return Handles.Add(new GdiBitmap(Surface.Of(width, height, DeviceContext.Of(context)?.Surface.Scale ?? Screen.Scale, opaque: true)));
        }
        int stride = Dib.StrideOf(width, header->BitCount);
        OwnBits memory = new(stride * height);
        *bits = memory.At;
        bool bottomUp = header->Height > 0;
        Surface surface = header->BitCount == 32 ? Surface.Over(memory, width, height, stride, bottomUp) : Surface.Of(width, height, 1, opaque: true).With(memory);
        uint[] colors = new Span<uint>((byte*)header + header->Size, Dib.ColorsOf(header)).ToArray();
        return Handles.Add(new GdiBitmap(surface) { Memory = memory, BitCount = header->BitCount, IsBottomUp = bottomUp, Colors = colors });
    }

    /// <summary>A bitmap's shape written to a header that names no depth, else its rows at 32 bits a pixel, the lowest first where
    /// the header's height is positive. How many rows there were.</summary>
    public static int GetDIBits(nint context, nint bitmap, uint first, uint rows, uint* bits, BitmapHeader* header, uint usage)
    {
        if (Handles.Of<GdiBitmap>(bitmap) is not { } held)
        {
            return 0;
        }
        (int width, int height) = (held.Surface.Width, held.Surface.Height);
        if (bits == null)
        {
            const uint MaskedColors = 3;
            if (header->BitCount == 0)
            {
                (header->Width, header->Height, header->Planes, header->BitCount, header->Compression, header->SizeImage, header->ColorsUsed) =
                    (width, height, 1, (ushort)held.BitCount, held.BitCount == 32 ? MaskedColors : 0, (uint)(held.Stride * height), 0);
            }
            return height;
        }
        if (header->BitCount != 32)
        {
            Failures.Tell($"GetDIBits does not write {header->BitCount} bits a pixel");
            return 0;
        }
        held.Read();
        int given = Math.Abs(header->Height);
        int copied = 0;
        for (int y = 0; y < rows && y + first < Math.Min(given, height); y++, copied++)
        {
            int row = y + (int)first;
            int from = header->Height > 0 ? height - 1 - row : row;
            for (int x = 0; x < Math.Min(header->Width, width); x++)
            {
                bits[(y * header->Width) + x] = (uint)held.Surface.Bitmap.GetPixel((int)(x * held.Surface.Scale), (int)(from * held.Surface.Scale)) & 0xFFFFFF;
            }
        }
        return copied;
    }

    /// <summary>A bitmap's rows as they lie one after another, from the highest, each a whole number of 16 bits long: one bit a pixel (1 white), or 32. How many bytes
    /// of them were given.</summary>
    public static int GetBitmapBits(nint bitmap, int room, byte* bits)
    {
        const int Byte = 8;
        if (Handles.Of<GdiBitmap>(bitmap) is not { } held || bits == null)
        {
            return 0;
        }
        if (held.BitCount is not (1 or 32))
        {
            Failures.Tell($"GetBitmapBits does not write {held.BitCount} bits a pixel");
            return 0;
        }
        held.Read();
        (int width, int height, int stride) = (held.Surface.Width, held.Surface.Height, ((held.Surface.Width * held.BitCount) + 15) / 16 * 2);
        Span<byte> into = new(bits, Math.Max(0, Math.Min(room, stride * height)));
        into.Clear();
        for (int at = 0; at < width * height; at++)
        {
            (int x, int y) = (at % width, at / width);
            uint color = (uint)held.Surface.Bitmap.GetPixel((int)(x * held.Surface.Scale), (int)(y * held.Surface.Scale)) & 0xFFFFFF;
            int place = (y * stride) + (x * held.BitCount / Byte);
            if (held.BitCount == 1 && place < into.Length)
            {
                into[place] |= color == 0 ? (byte)0 : (byte)(0x80 >> (x % Byte));
            }
            else if (held.BitCount != 1 && place + sizeof(uint) <= into.Length)
            {
                MemoryMarshal.Write(into[place..], color);
            }
        }
        return into.Length;
    }
}
