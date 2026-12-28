using System.Buffers.Binary;
using System.IO.Compression;

namespace Passenger.WindowsForms.Build;

/// <summary>A square .png as icons hold them: of 8 bits a color, its rows in their order.</summary>
internal static class PngPicture
{
    public static ReadOnlySpan<byte> Begins => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Its side and its pixels in blue, green, red and how much of each shows; null for one written otherwise.</summary>
    public static (int Side, byte[] Pixels)? Read(ReadOnlySpan<byte> png)
    {
        const int Most = 1024, Gray = 0, Colors = 2, Palette = 3, GrayShown = 4, ColorsShown = 6;
        using MemoryStream packed = new();
        ReadOnlySpan<byte> palette = [], shows = [], header = [];
        for (ReadOnlySpan<byte> left = png[Begins.Length..]; left.Length >= 12;)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(left);
            if (length > left.Length - 12)
            {
                return null;
            }
            ReadOnlySpan<byte> kind = left.Slice(4, 4), data = left.Slice(8, (int)length);
            if (kind.SequenceEqual("IHDR"u8))
            {
                header = data;
            }
            else if (kind.SequenceEqual("PLTE"u8))
            {
                palette = data;
            }
            else if (kind.SequenceEqual("tRNS"u8))
            {
                shows = data;
            }
            else if (kind.SequenceEqual("IDAT"u8))
            {
                packed.Write(data);
            }
            left = left[((int)length + 12)..];
        }
        // Width, height, bits a color, what a pixel is, two that are always 0, and whether its rows come in passes.
        if (header.Length < 13 || BinaryPrimitives.ReadInt32BigEndian(header) is not (> 0 and <= Most and var side) || BinaryPrimitives.ReadInt32BigEndian(header[4..]) != side || header[8] != 8 || header[12] != 0
            || header[9] switch { Gray or Palette => 1, GrayShown => 2, Colors => 3, ColorsShown => 4, _ => 0 } is not (> 0 and var size))
        {
            return null;
        }
        byte[] rows = new byte[((side * size) + 1) * side];
        packed.Position = 0;
        try
        {
            using ZLibStream open = new(packed, CompressionMode.Decompress);
            open.ReadExactly(rows);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
        {
            return null;
        }
        byte[] pixels = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        {
            int at = y * ((side * size) + 1);
            Span<byte> row = rows.AsSpan(at + 1, side * size);
            ReadOnlySpan<byte> above = y == 0 ? new byte[row.Length] : rows.AsSpan(at - row.Length, row.Length);
            if (!Restore(rows[at], row, above, size))
            {
                return null;
            }
            for (int x = 0; x < side; x++)
            {
                ReadOnlySpan<byte> from = row.Slice(x * size, size);
                if (header[9] == Palette && (from[0] + 1) * 3 > palette.Length)
                {
                    return null;
                }
                ReadOnlySpan<byte> color = header[9] switch { Palette => palette.Slice(from[0] * 3, 3), Gray or GrayShown => [from[0], from[0], from[0]], _ => from[..3] };
                byte shown = header[9] switch { ColorsShown => from[3], GrayShown => from[1], Palette when from[0] < shows.Length => shows[from[0]], _ => 255 };
                ((ReadOnlySpan<byte>)[color[2], color[1], color[0], shown]).CopyTo(pixels.AsSpan(((y * side) + x) * 4));
            }
        }
        return (side, pixels);
    }

    /// <summary>A row as it was before its filter, one of five; whether it is one of them.</summary>
    private static bool Restore(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int size)
    {
        for (int i = 0; filter != 0 && i < row.Length; i++)
        {
            (int left, int up, int corner) = (i < size ? 0 : row[i - size], above[i], i < size ? 0 : above[i - size]);
            int guess = left + up - corner;
            row[i] += (byte)(filter switch
            {
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                _ => Math.Abs(guess - left) <= Math.Abs(guess - up) && Math.Abs(guess - left) <= Math.Abs(guess - corner) ? left : Math.Abs(guess - up) <= Math.Abs(guess - corner) ? up : corner,
            });
        }
        return filter <= 4;
    }
}
