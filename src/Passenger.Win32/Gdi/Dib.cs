using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Device-independent bitmaps' rows read into Skia's pixels, whatever their depth.</summary>
internal static unsafe class Dib
{
    public static int StrideOf(int width, int bits) => ((width * bits) + 31) / 32 * 4;

    /// <summary>How many colors a header's table holds.</summary>
    public static int ColorsOf(BitmapHeader* header) => header->BitCount > 8 ? 0 : header->ColorsUsed == 0 ? 1 << header->BitCount : (int)header->ColorsUsed;

    /// <summary>One pixel of a row as ARGB; a depth of 32 gives its highest byte as it stands, every other is opaque.</summary>
    public static uint At(byte* row, int x, int bits, uint* colors)
    {
        const uint Opaque = 0xFF000000;
        switch (bits)
        {
            case 32:
                return ((uint*)row)[x];
            case 24:
                return Opaque | row[x * 3] | ((uint)row[(x * 3) + 1] << 8) | ((uint)row[(x * 3) + 2] << 16);
            case 16:
                // Five bits a color, the highest passed over, each spread over eight.
                uint packed = ((ushort*)row)[x];
                (uint red, uint green, uint blue) = ((packed >> 10) & 0x1F, (packed >> 5) & 0x1F, packed & 0x1F);
                return Opaque | (((red << 3) | (red >> 2)) << 16) | (((green << 3) | (green >> 2)) << 8) | (blue << 3) | (blue >> 2);
            case 8 or 4 or 1:
                int at = (row[x * bits / 8] >> (8 - bits - (x * bits % 8))) & ((1 << bits) - 1);
                return Opaque | (colors[at] & ~Opaque);
            default:
                throw new NotSupportedException($"a bitmap of {bits} bits a pixel");
        }
    }

    /// <summary>The rows read into a picture as high as they are, or those of them from one on up to another, opaque throughout.</summary>
    public static void Read(SKBitmap into, byte* bits, int depth, uint* colors, bool bottomUp, int from = 0, int to = int.MaxValue)
    {
        int stride = StrideOf(into.Width, depth);
        int height = into.Height;
        PixelRows.Fill(into, (y, pixels) =>
        {
            byte* row = bits + ((nint)(bottomUp ? height - 1 - y : y) * stride);
            for (int x = 0; x < pixels.Length; x++)
            {
                pixels[x] = At(row, x, depth, colors) | 0xFF000000;
            }
        }, from, to);
    }
}
