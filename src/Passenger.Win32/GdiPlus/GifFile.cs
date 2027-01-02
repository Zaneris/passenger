using System.Buffers.Binary;

namespace Passenger.Win32;

/// <summary>A picture written as a GIF: in its own colors where 252 are enough, and else in the 252 Windows writes every GIF in, the error of each pixel spread over those after it. How much of it
/// shows through is lost, as on Windows.</summary>
internal static class GifFile
{
    private const int Reds = 6, Greens = 7, Blues = 6, Most = Reds * Greens * Blues, Table = 256;

    /// <param name="pixels">The picture's pixels (0xAARRGGBB), row by row from the top.</param>
    public static byte[] Write(uint[] pixels, int width, int height)
    {
        (uint[] colors, byte[] named) = Named(pixels) ?? (Windows(), Spread(pixels, width));
        using MemoryStream file = new();
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(size[2..], (ushort)height);
        file.Write("GIF89a"u8);
        file.Write(size);
        // A table of 256 colors for the whole file, eight bits each.
        file.Write([0xF7, 0, 0]);
        for (int i = 0; i < Table; i++)
        {
            uint color = i < colors.Length ? colors[i] : 0;
            file.Write([(byte)(color >> 16), (byte)(color >> 8), (byte)color]);
        }
        // What is drawn of it: the color behind the last is the one that would show through.
        file.Write([0x21, 0xF9, 4, 1, 0, 0, Most, 0]);
        file.Write([0x2C, 0, 0, 0, 0]);
        file.Write(size);
        file.WriteByte(0);
        Pack(file, named);
        file.WriteByte(0x3B);
        return file.ToArray();
    }

    /// <summary>The colors of a picture that has few, and each pixel's among them; null where there are too many.</summary>
    private static (uint[], byte[])? Named(uint[] pixels)
    {
        Dictionary<uint, byte> found = [];
        byte[] named = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint color = pixels[i] & 0xFFFFFF;
            if (!found.TryGetValue(color, out byte name))
            {
                if (found.Count == Most)
                {
                    return null;
                }
                found[color] = name = (byte)found.Count;
            }
            named[i] = name;
        }
        return ([.. found.OrderBy(each => each.Value).Select(each => each.Key)], named);
    }

    /// <summary>A part of a color at one of so many even steps.</summary>
    private static int Step(int step, int steps) => ((step * 255 * 2) + steps - 1) / ((steps - 1) * 2);

    private static int Nearest(int part, int steps) => ((Math.Clamp(part, 0, 255) * (steps - 1)) + 127) / 255;

    private static uint[] Windows() =>
        [.. Enumerable.Range(0, Most).Select(at => (uint)((Step(at / (Greens * Blues), Reds) << 16) | (Step(at / Blues % Greens, Greens) << 8) | Step(at % Blues, Blues)))];

    /// <summary>Each pixel as the nearest of Windows' colors, what that is off by carried on to the pixels right of it and below (Floyd and Steinberg).</summary>
    private static byte[] Spread(uint[] pixels, int width)
    {
        const int Right = 7, LeftBelow = 3, Below = 5, RightBelow = 1, Whole = 16;
        byte[] named = new byte[pixels.Length];
        // Three parts a pixel, with one more at each end to spread into.
        (int[] now, int[] next) = (new int[(width + 2) * 3], new int[(width + 2) * 3]);
        ReadOnlySpan<int> steps = [Reds, Greens, Blues];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % width;
            if (x == 0 && i > 0)
            {
                (now, next) = (next, now);
                Array.Clear(next);
            }
            int name = 0;
            for (int part = 0; part < 3; part++)
            {
                int at = ((x + 1) * 3) + part, wanted = (int)((pixels[i] >> (16 - (8 * part))) & 0xFF) + (now[at] / Whole), step = Nearest(wanted, steps[part]), off = wanted - Step(step, steps[part]);
                name = (name * steps[part]) + step;
                now[at + 3] += off * Right;
                next[at - 3] += off * LeftBelow;
                next[at] += off * Below;
                next[at + 3] += off * RightBelow;
            }
            named[i] = (byte)name;
        }
        return named;
    }

    /// <summary>The pixels packed as GIF has them (LZW): runs seen before by a number of their own, each in as many bits as the highest so far needs, in blocks of 255 bytes.</summary>
    private static void Pack(Stream file, byte[] named)
    {
        const int Bits = 8, Clear = 1 << Bits, End = Clear + 1, MostBits = 12, Block = 255;
        file.WriteByte(Bits);
        Dictionary<int, int> runs = [];
        byte[] block = new byte[Block];
        (int next, int wide, uint waiting, int bits, int filled) = (End + 1, Bits + 1, 0, 0, 0);
        Give(Clear);
        int run = named[0];
        for (int i = 1; i < named.Length; i++)
        {
            int longer = (run << Bits) | named[i];
            if (runs.TryGetValue(longer, out int known))
            {
                run = known;
                continue;
            }
            Give(run);
            if (next < 1 << MostBits)
            {
                wide += next == 1 << wide ? 1 : 0;
                runs[longer] = next++;
            }
            else
            {
                Give(Clear);
                runs.Clear();
                (next, wide) = (End + 1, Bits + 1);
            }
            run = named[i];
        }
        Give(run);
        // Who reads it has one run more by now than when the last was given.
        wide += next == 1 << wide && wide < MostBits ? 1 : 0;
        Give(End);
        if (bits > 0)
        {
            Put((byte)waiting);
        }
        if (filled > 0)
        {
            file.WriteByte((byte)filled);
            file.Write(block, 0, filled);
        }
        file.WriteByte(0);

        void Give(int code)
        {
            waiting |= (uint)code << bits;
            for (bits += wide; bits >= 8; bits -= 8, waiting >>= 8)
            {
                Put((byte)waiting);
            }
        }

        void Put(byte value)
        {
            block[filled++] = value;
            if (filled == Block)
            {
                file.WriteByte(Block);
                file.Write(block);
                filled = 0;
            }
        }
    }
}
