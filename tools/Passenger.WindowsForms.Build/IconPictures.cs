using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Passenger.Core;

namespace Passenger.WindowsForms.Build;

/// <summary>An app's icon as macOS and Linux take one, from the .ico Windows has it in: every picture in that is read, and a size it lacks is made of the next larger.</summary>
internal sealed class IconPictures
{
    private const int Pixel = 4, Solid = 255;

    /// <summary>A Mac's sizes of an icon, by their names in its file.</summary>
    private static readonly (string Name, int Side)[] Sizes = [("ic11", 32), ("ic12", 64), ("ic07", 128), ("ic08", 256), ("ic13", 256), ("ic09", 512), ("ic14", 512), ("ic10", 1024)];

    /// <summary>What a Mac's icon has at the least, enlarged where the .ico has only small ones.</summary>
    private const int Least = 128;

    /// <summary>Each picture's pixels by its side, in blue, green, red and how much of it shows.</summary>
    private readonly SortedDictionary<int, byte[]> pictures = [];

    private readonly Dictionary<int, int> depths = [];

    /// <summary>The pictures of an .ico; null where it holds none that can be read.</summary>
    public static IconPictures? Of(ReadOnlySpan<byte> file)
    {
        const int Directory = 6, Entry = 16, LengthAt = 8, OffsetAt = 12;
        IconPictures found = new();
        if (file.Length < Directory || BinaryPrimitives.ReadUInt16LittleEndian(file) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(file[2..]) != 1)
        {
            return null;
        }
        for (int i = 0, count = BinaryPrimitives.ReadUInt16LittleEndian(file[4..]); i < count && file.Length >= Directory + ((i + 1) * Entry); i++)
        {
            ReadOnlySpan<byte> entry = file.Slice(Directory + (i * Entry), Entry);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry[LengthAt..]), offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[OffsetAt..]);
            if (offset > file.Length || length > file.Length - offset)
            {
                continue;
            }
            ReadOnlySpan<byte> bits = file.Slice((int)offset, (int)length);
            // Several of one size differ in how many colors they have, the best last by custom.
            if ((bits.StartsWith(PngPicture.Begins) ? PngPicture.Read(bits) : Bitmap(bits)) is var (side, pixels) && (!found.pictures.ContainsKey(side) || Depth(entry) >= found.depths[side]))
            {
                (found.pictures[side], found.depths[side]) = (pixels, Depth(entry));
            }
        }
        return found.pictures.Count == 0 ? null : found;
    }

    private static int Depth(ReadOnlySpan<byte> entry) => BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);

    /// <summary>The largest as a .png.</summary>
    public byte[] Png() => Png(pictures.Keys.Last());

    /// <summary>A Mac's icon file.</summary>
    public byte[] Icns()
    {
        using MemoryStream file = new();
        file.Write("icns\0\0\0\0"u8);
        foreach ((string name, int side) in Sizes.Where(size => size.Side <= Math.Max(Least, pictures.Keys.Last())))
        {
            byte[] png = Png(side);
            file.Write(Encoding.ASCII.GetBytes(name));
            Number(file, png.Length + 8);
            file.Write(png);
        }
        file.Position = 4;
        Number(file, (int)file.Length);
        return file.ToArray();

        static void Number(Stream into, int number)
        {
            Span<byte> bytes = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(bytes, number);
            into.Write(bytes);
        }
    }

    private byte[] Png(int side) => PngFiles.OfBgra(Sized(side), side, side, side * Pixel);

    /// <summary>The picture of a size: the .ico's own, else each pixel the mean of those it covers in the next larger, or in the largest.</summary>
    private byte[] Sized(int side)
    {
        int from = pictures.Keys.FirstOrDefault(each => each >= side, pictures.Keys.Last());
        byte[] source = pictures[from];
        if (from == side)
        {
            return source;
        }
        byte[] made = new byte[side * side * Pixel];
        double step = (double)from / side;
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                double blue = 0, green = 0, red = 0, shows = 0, all = 0;
                for (int down = (int)(y * step); down < Math.Min(from, (y + 1) * step); down++)
                {
                    double high = Math.Min(down + 1, (y + 1) * step) - Math.Max(down, y * step);
                    for (int across = (int)(x * step); across < Math.Min(from, (x + 1) * step); across++)
                    {
                        double part = high * (Math.Min(across + 1, (x + 1) * step) - Math.Max(across, x * step));
                        int at = ((down * from) + across) * Pixel;
                        double shown = part * source[at + 3];
                        (blue, green, red, shows, all) = (blue + (shown * source[at]), green + (shown * source[at + 1]), red + (shown * source[at + 2]), shows + shown, all + part);
                    }
                }
                if (shows > 0)
                {
                    int into = ((y * side) + x) * Pixel;
                    (made[into], made[into + 1], made[into + 2], made[into + 3]) = ((byte)Math.Round(blue / shows), (byte)Math.Round(green / shows), (byte)Math.Round(red / shows), (byte)Math.Round(shows / all));
                }
            }
        }
        return made;
    }

    /// <summary>A bitmap as an .ico holds one: its rows from the bottom up, then a mask's.</summary>
    private static (int Side, byte[] Pixels)? Bitmap(ReadOnlySpan<byte> bits)
    {
        const int Header = 40, HeightAt = 8, DepthAt = 14, ColorsAt = 32, Most = 1024;
        if (bits.Length < Header || BinaryPrimitives.ReadUInt32LittleEndian(bits) != Header)
        {
            return null;
        }
        (int side, int height, int depth) = (BinaryPrimitives.ReadInt32LittleEndian(bits[4..]), BinaryPrimitives.ReadInt32LittleEndian(bits[HeightAt..]) / 2, BinaryPrimitives.ReadUInt16LittleEndian(bits[DepthAt..]));
        if (side != height || side is < 1 or > Most || depth is not (1 or 4 or 8 or 24 or 32))
        {
            return null;
        }
        int colors = depth > 8 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(bits[ColorsAt..]) is > 0 and <= 256 and var few ? few : 1 << depth;
        int rows = Header + (colors * Pixel), stride = ((side * depth) + 31) / 32 * 4, mask = rows + (stride * side), masks = (side + 31) / 32 * 4;
        if (mask > bits.Length)
        {
            return null;
        }
        byte[] pixels = new byte[side * side * Pixel];
        bool saysItself = false;
        for (int i = 0; i < side * side; i++)
        {
            (int x, int row) = (i % side, side - 1 - (i / side));
            ReadOnlySpan<byte> line = bits.Slice(rows + (row * stride), stride);
            int index = depth <= 8 ? (line[x * depth / 8] >> (8 - depth - (x * depth % 8))) & ((1 << depth) - 1) : 0;
            ReadOnlySpan<byte> color = depth <= 8 ? bits[(Header + (Math.Min(index, colors - 1) * Pixel))..] : line[(x * depth / 8)..];
            color[..3].CopyTo(pixels.AsSpan(i * Pixel));
            pixels[(i * Pixel) + 3] = depth == 32 ? color[3] : (byte)Solid;
            saysItself |= depth == 32 && color[3] != 0;
        }
        // One of 32 bits that shows nothing at all is from before they said how much shows, by its mask alone.
        for (int i = 0; !saysItself && i < side * side; i++)
        {
            int at = mask + ((side - 1 - (i / side)) * masks) + (i % side / 8);
            pixels[(i * Pixel) + 3] = at < bits.Length && (bits[at] & (0x80 >> (i % side % 8))) != 0 ? (byte)0 : (byte)Solid;
        }
        return (side, pixels);
    }
}
