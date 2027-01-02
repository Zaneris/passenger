using System.Buffers.Binary;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>An icon or a cursor: its picture, and the point of it that points.</summary>
internal sealed class GdiIcon(SKBitmap picture, int x = -1, int y = -1, uint[]? colors = null)
{
    private const int HeaderSize = 40, DirectorySize = 6, EntrySize = 16, EntryPoint = 4, EntryLength = 8, EntryOffset = 12, CursorKind = 2;

    public SKBitmap Picture { get; } = picture.Weighed();

    /// <summary>Its colors (0xAARRGGBB) row by row: as its file has them, those of pixels that show nothing too, or as near as its picture does.</summary>
    public uint[] Colors => colors ?? PixelRows.Part(Picture, 0, 0, Picture.Width, Picture.Height);

    /// <summary>The point that points: an icon's is its middle.</summary>
    public Point Spot { get; } = new(x < 0 ? picture.Width / 2 : x, y < 0 ? picture.Height / 2 : y);

    public bool IsIcon => Spot.X == Picture.Width / 2 && Spot.Y == Picture.Height / 2;

    public static SKBitmap Blank(int width, int height)
    {
        SKBitmap blank = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        blank.Erase(SKColors.Transparent);
        return blank.Weighed();
    }

    /// <summary>A .cur's or .ico's first picture, as its directory says where it lies; null where it is neither.</summary>
    public static GdiIcon? FromFile(ReadOnlySpan<byte> file)
    {
        if (file.Length < DirectorySize + EntrySize || BinaryPrimitives.ReadUInt16LittleEndian(file) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(file[4..]) == 0)
        {
            return null;
        }
        ReadOnlySpan<byte> entry = file.Slice(DirectorySize, EntrySize);
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryOffset..]);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryLength..]);
        if (offset > file.Length || length > file.Length - offset || FromBits(file.Slice((int)offset, (int)length)) is not var (picture, colors))
        {
            return null;
        }
        return BinaryPrimitives.ReadUInt16LittleEndian(file[2..]) == CursorKind
            ? new GdiIcon(picture, BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryPoint..]), BinaryPrimitives.ReadUInt16LittleEndian(entry[(EntryPoint + 2)..]), colors) : new GdiIcon(picture, colors: colors);
    }

    /// <summary>A picture as an icon's file holds one: a PNG, or a bitmap whose rows are followed by a mask's.</summary>
    public static (SKBitmap Picture, uint[]? Colors)? FromBits(ReadOnlySpan<byte> bits)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47];
        if (bits.StartsWith(png))
        {
            return SKBitmap.Decode(bits) is { } read ? (read, null) : null;
        }
        if (bits.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(bits) != HeaderSize)
        {
            return null;
        }
        const int WidthAt = 4, HeightAt = 8, DepthAt = 14, ColorsAt = 32, Palettes = 8;
        (int width, int height, int depth) = (BinaryPrimitives.ReadInt32LittleEndian(bits[WidthAt..]), BinaryPrimitives.ReadInt32LittleEndian(bits[HeightAt..]) / 2, BinaryPrimitives.ReadUInt16LittleEndian(bits[DepthAt..]));
        int colors = BinaryPrimitives.ReadInt32LittleEndian(bits[ColorsAt..]);
        int palette = depth > Palettes ? 0 : colors == 0 ? 1 << depth : colors;
        (int stride, int maskStride) = (Dib.StrideOf(width, depth), Dib.StrideOf(width, 1));
        int pixels = HeaderSize + (palette * sizeof(uint));
        int mask = pixels + (stride * height);
        if (width <= 0 || height <= 0 || mask > bits.Length)
        {
            return null;
        }
        bool hasMask = mask + (maskStride * height) <= bits.Length;
        SKBitmap made = Blank(width, height);
        uint[] given = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = bits.Slice(pixels + ((height - 1 - y) * stride), stride);
            for (int x = 0; x < width; x++)
            {
                uint color = depth switch
                {
                    32 => BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]),
                    24 => 0xFF000000u | row[x * 3] | ((uint)row[(x * 3) + 1] << 8) | ((uint)row[(x * 3) + 2] << 16),
                    16 => 0xFF000000u | Five(row, x, 10) << 16 | Five(row, x, 5) << 8 | Five(row, x, 0),
                    _ => 0xFF000000u | BinaryPrimitives.ReadUInt32LittleEndian(bits[(HeaderSize + (4 * ((row[x * depth / 8] >> (8 - depth - (x * depth % 8))) & ((1 << depth) - 1))))..]),
                };
                bool hidden = depth != 32 && hasMask && (bits[mask + ((height - 1 - y) * maskStride) + (x / 8)] & (0x80 >> (x % 8))) != 0;
                given[(y * width) + x] = hidden ? 0 : color;
                made.SetPixel(x, y, new SKColor(given[(y * width) + x]));
            }
        }
        return (made, given);

        // Five bits of each color, the highest of them again below so that the brightest is white.
        static uint Five(ReadOnlySpan<byte> row, int x, int from) => ((uint)BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) >> from & 0x1F) is var five ? five << 3 | five >> 2 : 0;
    }

    /// <summary>An .ico file of this one picture, as a bitmap of 32 bits a pixel, which every reader of icons takes, and a mask that hides
    /// nothing, as its pixels say themselves how much of them shows.</summary>
    public byte[] ToFile()
    {
        const int IconKind = 1, Depth = 32, Planes = 1, Most = 256;
        (int width, int height) = (Picture.Width, Picture.Height);
        int rows = width * sizeof(uint) * height, mask = Dib.StrideOf(width, 1) * height, bits = DirectorySize + EntrySize;
        byte[] file = new byte[bits + HeaderSize + rows + mask];
        Span<byte> entry = file.AsSpan(DirectorySize), header = file.AsSpan(bits);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2), IconKind);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), 1);
        // A side of 256 is written as 0.
        (entry[0], entry[1]) = ((byte)(width % Most), (byte)(height % Most));
        BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], Planes);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], Depth);
        BinaryPrimitives.WriteInt32LittleEndian(entry[EntryLength..], HeaderSize + rows + mask);
        BinaryPrimitives.WriteInt32LittleEndian(entry[EntryOffset..], bits);
        // BITMAPINFOHEADER, its height that of the picture and its mask.
        BinaryPrimitives.WriteInt32LittleEndian(header, HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], height * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], Planes);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], Depth);
        BinaryPrimitives.WriteInt32LittleEndian(header[20..], rows + mask);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(header[(HeaderSize + ((((height - 1 - y) * width) + x) * sizeof(uint)))..], (uint)Picture.GetPixel(x, y));
            }
        }
        return file;
    }

    /// <summary>The same icon at another size, or a copy of it at its own.</summary>
    public GdiIcon At(int width, int height) => (width, height) == (Picture.Width, Picture.Height) || width <= 0 || height <= 0
        ? new GdiIcon(Picture.Copy(), Spot.X, Spot.Y, colors)
        : new GdiIcon(Picture.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)), Spot.X * width / Picture.Width, Spot.Y * height / Picture.Height);

    public void Draw(DeviceContext context, SKRect at)
    {
        using SKImage image = SKImage.FromBitmap(Picture);
        context.Draw(canvas => canvas.DrawImage(image, at, new SKSamplingOptions(SKFilterMode.Linear)));
    }
}
