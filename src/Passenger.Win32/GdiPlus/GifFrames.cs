using System.Buffers.Binary;

namespace Passenger.Win32;

/// <summary>A GIF as GDI+ reads it: its frames by where each lies in the file, which is kept as it is, and one of them shown at a time, made of those before it. Its ground is a color, where
/// browsers show through: the unseen one of its first frame, or the one the file names.</summary>
internal sealed class GifFrames
{
    private const int MostCodes = 1 << 12, MostPixels = 1 << 29;

    /// <summary>A frame: where it lies in the picture, what becomes of it before the next, how long it is shown, its unseen color by number, its colors and its packed pixels.</summary>
    private sealed record Frame(int X, int Y, int Width, int Height, int After, int Delay, int? Unseen, uint[] Colors, bool IsLaced, int Data);

    private readonly List<Frame> frames = [];
    private readonly uint[] colors;
    private readonly uint[] shown;
    private readonly uint ground;
    private uint[]? before;

    /// <summary>The frame that is shown; none before the first.</summary>
    private int at = -1;

    public byte[] File { get; }
    public int Width { get; }
    public int Height { get; }
    public int Count => frames.Count;

    /// <summary>What the file says beside its pixels (PropertyTag).</summary>
    public PictureProperty[] Properties { get; }

    public bool HasUnseen => frames[0].Unseen is not null;

    /// <summary>A file's frames, those alone that are there to their end, but for the first; null for a file that isn't a GIF or has none.</summary>
    public static GifFrames? Of(byte[] file) => file.AsSpan().StartsWith("GIF8"u8) && file.Length > 13
        && (long)BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6)) * BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(8)) is > 0 and < MostPixels && new GifFrames(file) is { Count: > 0 } read ? read : null;

    private GifFrames(byte[] file)
    {
        const int Head = 13;
        File = file;
        (Width, Height) = (Half(6), Half(8));
        int at = Head, repeats = 1;
        bool hasColors = (file[10] & 0x80) != 0;
        colors = hasColors ? ColorsAt(file[10], ref at) : [];
        (int after, int delay, int? unseen) = (0, 0, null);
        while (at + 1 < file.Length)
        {
            const byte Extension = 0x21, Control = 0xF9, Application = 0xFF, Picture = 0x2C;
            if (file[at] == Picture && at + 10 < file.Length)
            {
                int said = file[at + 9], data = at + 10;
                uint[] own = (said & 0x80) != 0 ? ColorsAt(said, ref data) : colors;
                Frame frame = new(Half(at + 1), Half(at + 3), Half(at + 5), Half(at + 7), after, delay, unseen, own, (said & 0x40) != 0, data);
                at = BlocksEnd(data + 1);
                if (at <= file.Length || frames.Count == 0)
                {
                    frames.Add(frame);
                }
                // What was said of it holds for the next too, unless that has a word of its own.
            }
            else if (file[at] == Extension)
            {
                if (file[at + 1] == Control && at + 7 < file.Length)
                {
                    (after, delay, unseen) = ((file[at + 3] >> 2) & 7, Half(at + 4), (file[at + 3] & 1) != 0 ? file[at + 6] : null);
                }
                else if (file[at + 1] == Application && at + 18 < file.Length && file.AsSpan(at + 3, 11) is var by && (by.SequenceEqual("NETSCAPE2.0"u8) || by.SequenceEqual("ANIMEXTS1.0"u8)))
                {
                    repeats = Half(at + 16);
                }
                at = BlocksEnd(at + 2);
            }
            else
            {
                break;
            }
        }
        Properties = frames.Count == 0 ? [] : [.. PropertiesOf(hasColors, repeats)];
        shown = Count > 1 ? new uint[Width * Height] : [];
        ground = Count == 0 ? 0 : frames[0].Unseen is { } name ? ColorOf(colors, name) & 0xFFFFFF : ColorOf(colors, file[11]);
    }

    private IEnumerable<PictureProperty> PropertiesOf(bool hasColors, int repeats)
    {
        const int Delays = 0x5100, Repeats = 0x5101, Colors = 0x5102, Ground = 0x5103, Unseen = 0x5104;
        byte[] delays = new byte[frames.Count * sizeof(uint)], times = new byte[sizeof(ushort)];
        for (int i = 0; i < frames.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * sizeof(uint)), frames[i].Delay);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(times, (ushort)repeats);
        yield return new PictureProperty(Delays, PictureProperty.Longs, delays);
        yield return new PictureProperty(Repeats, PictureProperty.Shorts, times);
        if (hasColors)
        {
            yield return new PictureProperty(Colors, PictureProperty.Bytes, File[13..(13 + (colors.Length * 3))]);
            yield return new PictureProperty(Ground, PictureProperty.Bytes, [File[11]]);
        }
        if (frames[0].Unseen is { } unseen)
        {
            yield return new PictureProperty(Unseen, PictureProperty.Bytes, [(byte)unseen]);
        }
    }

    private int Half(int at) => BinaryPrimitives.ReadUInt16LittleEndian(File.AsSpan(at));

    private static uint ColorOf(uint[] colors, int name) => name < colors.Length ? colors[name] : 0;

    /// <summary>A table of as many colors as a byte before it says, as far as the file has it.</summary>
    private uint[] ColorsAt(int said, ref int at)
    {
        uint[] table = new uint[2 << (said & 7)];
        for (int i = 0; i < table.Length; i++, at += 3)
        {
            table[i] = at + 2 < File.Length ? 0xFF000000 | ((uint)File[at] << 16) | ((uint)File[at + 1] << 8) | File[at + 2] : 0xFF000000;
        }
        return table;
    }

    /// <summary>Where a row of blocks ends; behind the file where one of them does.</summary>
    private int BlocksEnd(int at)
    {
        while (at < File.Length && File[at] != 0)
        {
            at += File[at] + 1;
        }
        return at + 1;
    }

    /// <summary>The one frame of a GIF that doesn't move: its pixels by the numbers of their colors, in a picture of eight bits.</summary>
    public PictureRows Alone()
    {
        Frame frame = frames[0];
        uint[] own = [.. frame.Colors];
        bool isWhole = frame is { X: 0, Y: 0 } && frame.Width >= Width && frame.Height >= Height;
        if (frame.Unseen is { } unseen && unseen < own.Length)
        {
            own[unseen] &= 0xFFFFFF;
        }
        PictureRows rows = new(Width, Height, PixelFormat.Indexed8) { Palette = own, Flags = FlagsOf(own) };
        byte around = frame.Unseen is null && File[11] < own.Length ? File[11] : (byte)0;
        byte[] names = Unpacked(frame);
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = RowOf(rows, y);
            row.Fill(around);
            if (y >= frame.Y && y < frame.Y + frame.Height)
            {
                for (int x = frame.X; x < Math.Min(Width, frame.X + frame.Width); x++)
                {
                    byte name = names[((y - frame.Y) * frame.Width) + x - frame.X];
                    row[x] = isWhole || name != frame.Unseen ? name : row[x];
                }
            }
        }
        return rows;
    }

    private static unsafe Span<byte> RowOf(PictureRows rows, int y) => new(rows.Row(y), rows.Width);

    /// <summary>What a program is told of the colors: whether one is seen through, or all are grays.</summary>
    private static int FlagsOf(uint[] colors)
    {
        const int SeenThrough = 1, Grays = 2;
        return (colors.Any(each => each < 0xFF000000) ? SeenThrough : 0) | (colors.All(each => (byte)each == (byte)(each >> 8) && (byte)each == (byte)(each >> 16)) ? Grays : 0);
    }

    /// <summary>A frame as it is seen, one of these colors (0xAARRGGBB) for each pixel of the picture. From the one shown on where that lies before it, else from the first.</summary>
    public ReadOnlySpan<uint> Show(int wanted)
    {
        if (wanted < at || at < 0)
        {
            (at, before) = (-1, null);
            Array.Fill(shown, ground);
        }
        while (at < wanted)
        {
            if (at >= 0)
            {
                Leave(frames[at]);
            }
            Draw(frames[++at]);
        }
        return shown;
    }

    /// <summary>What becomes of a frame before the next: it stays, its place is the ground's again, or what was there before it is.</summary>
    private void Leave(Frame frame)
    {
        const int Cleared = 2, PutBack = 3;
        if (frame.After == PutBack && before is not null)
        {
            before.CopyTo(shown, 0);
        }
        else if (frame.After == Cleared)
        {
            for (int y = frame.Y; y < Math.Min(Height, frame.Y + frame.Height); y++)
            {
                int from = Math.Min(Width, frame.X);
                shown.AsSpan((y * Width) + from, Math.Min(Width, frame.X + frame.Width) - from).Fill(ground);
            }
        }
    }

    private void Draw(Frame frame)
    {
        const int PutBack = 3;
        if (frame.After == PutBack)
        {
            shown.CopyTo(before ??= new uint[shown.Length], 0);
        }
        byte[] names = Unpacked(frame);
        for (int y = 0; y < Math.Min(frame.Height, Height - frame.Y); y++)
        {
            for (int x = 0; x < Math.Min(frame.Width, Width - frame.X); x++)
            {
                byte name = names[(y * frame.Width) + x];
                if (name != frame.Unseen)
                {
                    shown[((frame.Y + y) * Width) + frame.X + x] = ColorOf(frame.Colors, name);
                }
            }
        }
    }

    /// <summary>A frame's pixels by the numbers of their colors, row by row from the top, as far as they are there (LZW).</summary>
    private byte[] Unpacked(Frame frame)
    {
        byte[] names = new byte[(long)frame.Width * frame.Height <= Array.MaxLength ? frame.Width * frame.Height : 0];
        int least = frame.Data < File.Length ? File[frame.Data] : 0;
        if (least is < 1 or > 8 || names.Length == 0)
        {
            return names;
        }
        (int fresh, int end) = (1 << least, (1 << least) + 1);
        ushort[] earlier = new ushort[MostCodes];
        byte[] last = new byte[MostCodes], run = new byte[MostCodes + 1];
        for (int i = 0; i < fresh; i++)
        {
            last[i] = (byte)i;
        }
        (int next, int wide, int previous, int written, byte first) = (end + 1, least + 1, -1, 0, 0);
        (int from, int left, uint waiting, int bits) = (frame.Data + 1, 0, 0, 0);
        while (written < names.Length)
        {
            while (bits < wide)
            {
                if (left == 0)
                {
                    left = from < File.Length ? File[from++] : 0;
                }
                if (left == 0 || from >= File.Length)
                {
                    return Placed(frame, names);
                }
                waiting |= (uint)File[from++] << bits;
                (left, bits) = (left - 1, bits + 8);
            }
            int code = (int)(waiting & ((1u << wide) - 1));
            (waiting, bits) = (waiting >> wide, bits - wide);
            if (code == fresh)
            {
                (next, wide, previous) = (end + 1, least + 1, -1);
                continue;
            }
            if (code == end || code > next || (code == next && previous < 0))
            {
                break;
            }
            int length = 0, each = code;
            if (code == next)
            {
                // The run it is about to name: the last once more, with its own first behind it.
                (run[length++], each) = (first, previous);
            }
            for (; each > end; each = earlier[each])
            {
                run[length++] = last[each];
            }
            first = last[each];
            run[length++] = first;
            while (length > 0 && written < names.Length)
            {
                names[written++] = run[--length];
            }
            if (previous >= 0 && next < MostCodes)
            {
                (earlier[next], last[next]) = ((ushort)previous, first);
                next++;
                wide += next == 1 << wide && wide < 12 ? 1 : 0;
            }
            previous = code;
        }
        return Placed(frame, names);
    }

    /// <summary>The rows each in its place, where the file has every eighth first.</summary>
    private static byte[] Placed(Frame frame, byte[] names)
    {
        if (!frame.IsLaced)
        {
            return names;
        }
        byte[] placed = new byte[names.Length];
        int read = 0;
        foreach ((int from, int step) in ((int, int)[])[(0, 8), (4, 8), (2, 4), (1, 2)])
        {
            for (int y = from; y < frame.Height; y += step, read += frame.Width)
            {
                names.AsSpan(read, frame.Width).CopyTo(placed.AsSpan(y * frame.Width));
            }
        }
        return placed;
    }
}
