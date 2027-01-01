using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>Pictures of several frames, as GIFs that move: how many a file is said to have and of which dimension, what each shows by what its file says is to become of the one before,
/// what the file says beside them (delays, how often it repeats, palettes), and what becomes of it all in a clone, a copy and a file saved of it.</summary>
internal static class Frames
{
    private const int Across = 6, Down = 4;

    private static readonly byte[] Global = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0], Local = [16, 16, 16, 64, 64, 64, 128, 128, 128, 240, 240, 240];

    /// <summary>A frame as its file has it: its place, what is to become of it (0 to 3), how long it is shown in hundredths, its unseen color by number, and the number all its pixels have
    /// but every third.</summary>
    private sealed record Frame(int X, int Y, int Width, int Height, int After, int Delay, int? Unseen, int Color, bool HasOwnColors = false, bool IsLaced = false, bool HasControl = true);

    private static readonly Frame Whole = new(0, 0, Across, Down, 0, 10, null, 0);

    private static readonly (string Name, int? Repeats, Frame[] Frames, int Ground)[] Files =
    [
        ("one frame", null, [Whole], 0),
        ("one that repeats", 0, [Whole], 0),
        ("one without a control", null, [Whole with { HasControl = false }], 0),
        ("two", 0, [Whole, Whole with { Color = 1, Delay = 25 }], 0),
        ("two that don't repeat", null, [Whole, Whole with { Color = 1, Delay = 0 }], 0),
        ("three times", 3, [Whole, Whole with { Color = 1, Delay = 65535 }], 2),
        ("a part over it", 0, [Whole, new(1, 1, 3, 2, 0, 5, null, 1), new(3, 0, 3, 3, 0, 5, null, 2)], 1),
        ("a part that stays", 0, [Whole with { After = 1 }, new(1, 1, 3, 2, 1, 5, null, 1), new(3, 0, 3, 3, 1, 5, null, 2)], 1),
        ("a part cleared", 0, [Whole with { After = 1 }, new(1, 1, 3, 2, 2, 5, null, 1), new(3, 0, 2, 3, 2, 5, null, 2), new(0, 0, 1, 1, 1, 5, null, 3)], 1),
        ("all of it cleared", 0, [Whole with { After = 2 }, new(1, 1, 3, 2, 0, 5, null, 1), new(3, 0, 2, 3, 0, 5, null, 2)], 1),
        ("a part put back", 0, [Whole with { After = 1 }, new(1, 1, 3, 2, 3, 5, null, 1), new(3, 0, 2, 3, 3, 5, null, 2), new(0, 0, 1, 1, 1, 5, null, 3)], 1),
        ("the first put back", 0, [Whole with { After = 3 }, new(1, 1, 3, 2, 1, 5, null, 1)], 1),
        ("unseen pixels", 0, [Whole with { Unseen = 3 }, Whole with { Color = 1, Unseen = 3 }, new(1, 1, 4, 2, 2, 5, 3, 2), Whole with { Color = 3, Unseen = 3 }], 0),
        ("a first that is a part", 0, [new(1, 1, 3, 2, 1, 5, null, 1), new(3, 0, 2, 3, 1, 5, null, 2)], 1),
        ("a first that is a part, with unseen pixels", 0, [new(1, 1, 3, 2, 2, 5, 3, 1), new(3, 0, 2, 3, 2, 5, 3, 2), new(0, 0, 1, 1, 1, 5, 3, 0)], 1),
        ("colors of its own", 0, [Whole, Whole with { HasOwnColors = true }, new(0, 0, 2, 2, 0, 5, null, 3, HasOwnColors: true)], 0),
        ("laced", 0, [Whole with { IsLaced = true }, Whole with { Color = 1, IsLaced = true }], 0),
        ("a part that passes its edge", 0, [Whole, new(4, 2, 5, 5, 1, 5, null, 1)], 0),
        ("unseen pixels in a later one alone", 0, [Whole with { After = 1 }, new(1, 1, 3, 2, 2, 5, 3, 1), new(5, 3, 1, 1, 1, 5, null, 2)], 1),
        ("unseen pixels in a later one alone, all cleared", 0, [Whole with { After = 2 }, new(1, 1, 3, 2, 1, 5, 3, 1), new(5, 3, 1, 1, 1, 5, null, 2)], 1),
        ("unseen pixels in the first alone", 0, [Whole with { After = 2, Unseen = 3 }, new(1, 1, 3, 2, 2, 5, null, 1), new(5, 3, 1, 1, 1, 5, null, 2)], 1),
        ("other unseen pixels in each", 0, [new(1, 1, 3, 2, 2, 5, 3, 1), new(0, 0, 5, 3, 2, 5, 0, 2), new(5, 3, 1, 1, 1, 5, 2, 0)], 1),
        ("no colors for all", 0, [new(1, 1, 3, 2, 1, 5, null, 1, HasOwnColors: true), new(0, 0, 2, 2, 2, 5, null, 3, HasOwnColors: true), new(5, 3, 1, 1, 1, 5, null, 2, HasOwnColors: true)], -1),
        ("a ground beyond its colors", 0, [new(1, 1, 3, 2, 2, 5, null, 1), new(5, 3, 1, 1, 1, 5, null, 2)], 200),
        ("one that is a part", 0, [new(1, 1, 3, 2, 1, 5, null, 1)], 1),
        ("one that is a part, with unseen pixels", 0, [new(1, 1, 3, 2, 1, 5, 3, 1)], 1),
        ("one with unseen pixels", 0, [Whole with { Unseen = 3 }], 1),
        ("one with unseen pixels, and a ground", 0, [Whole with { Unseen = 0 }], 2),
        ("one a part less a row", 0, [new(0, 0, Across, Down - 1, 1, 5, 3, 1)], 2),
        ("one with colors of its own", 0, [Whole with { HasOwnColors = true }], 1),
        ("a control on one alone", 0, [Whole, Whole with { Color = 1, HasControl = false }, Whole with { Color = 2, Delay = 7 }], 0),
    ];

    public static void Ask()
    {
        foreach ((string name, int? repeats, Frame[] frames, int ground) in Files)
        {
            byte[] file = Made(repeats, frames, ground);
            Said(name, file);
            Shown(name, file, frames.Length);
        }
        byte[] moving = Made(0, Files.First(each => each.Name == "a part put back").Frames, 1);
        Saved(moving);
        Others();
        Cut(moving);
        Played(Made(0, [Whole with { Delay = 10 }, Whole with { Color = 1, Delay = 20 }, Whole with { Color = 2, Delay = 0 }], 0));
    }

    private static string Tried(Func<string> asks)
    {
        try
        {
            return asks();
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or InvalidOperationException or OutOfMemoryException or NotSupportedException)
        {
            return $"{e.GetType().Name} {e.HResult:X}";
        }
    }

    private static string Counts(Image read) => string.Join(' ', read.FrameDimensionsList.Select(each => $"{Dimension(each)} {Tried(() => $"{read.GetFrameCount(new FrameDimension(each))}")}"));

    private static string Dimension(Guid id) => id == FrameDimension.Time.Guid ? "time" : id == FrameDimension.Page.Guid ? "page" : id == FrameDimension.Resolution.Guid ? "resolution" : $"{id}";

    private static void Said(string name, byte[] file)
    {
        using MemoryStream stream = new(file);
        using Image read = Image.FromStream(stream);
        Program.Tell($"{name}: what it is", $"{read.Width}x{read.Height} {read.PixelFormat} {read.RawFormat} {(ImageFlags)read.Flags} {Counts(read)}, moves {ImageAnimator.CanAnimate(read)}");
        foreach (FrameDimension other in new[] { FrameDimension.Time, FrameDimension.Page, FrameDimension.Resolution })
        {
            Program.Tell($"{name}: by {Dimension(other.Guid)}", $"{Tried(() => $"{read.GetFrameCount(other)}")}, chosen {Tried(() => $"{read.SelectActiveFrame(other, 0)}")}, one there isn't {Tried(() => $"{read.SelectActiveFrame(other, 99)}")}");
        }
        foreach (PropertyItem each in read.PropertyItems)
        {
            Program.Tell($"{name}: property {each.Id:X}", $"type {each.Type}, {each.Len} bytes, {Convert.ToHexString(each.Value!)}");
        }
        Program.Tell($"{name}: a property there isn't", Tried(() => $"{read.GetPropertyItem(0x112)!.Len}"));
        Program.Tell($"{name}: its palette", $"{read.Palette.Flags} {string.Join(' ', read.Palette.Entries.Take(6).Select(each => $"{each.ToArgb():X8}"))} of {read.Palette.Entries.Length}");
    }

    /// <summary>Each frame from the first on, then the first and the last again, as a program that goes back asks.</summary>
    private static void Shown(string name, byte[] file, int count)
    {
        using MemoryStream stream = new(file);
        using Bitmap read = new(stream);
        foreach (int at in Enumerable.Range(0, count).Concat([0, count - 1, count / 2]))
        {
            string chosen = Tried(() => $"{read.SelectActiveFrame(FrameDimension.Time, at)}");
            Program.Tell($"{name}: frame {at}", $"{chosen} {read.PixelFormat} {Pixels(read)}, delays {Tried(() => Convert.ToHexString(read.GetPropertyItem(0x5100)!.Value!))}");
        }
    }

    private static string Pixels(Bitmap read)
    {
        List<uint> seen = [];
        string rows = string.Join('/', Enumerable.Range(0, read.Height).Select(y => string.Concat(Enumerable.Range(0, read.Width).Select(x =>
        {
            uint color = (uint)read.GetPixel(x, y).ToArgb();
            if (!seen.Contains(color))
            {
                seen.Add(color);
            }
            return (char)('a' + seen.IndexOf(color));
        }))));
        return $"{rows} {string.Join(' ', seen.Select(each => $"{each:X8}"))}";
    }

    private static void Saved(byte[] file)
    {
        foreach (int at in new[] { 0, 2 })
        {
            using MemoryStream stream = new(file);
            using Bitmap read = new(stream);
            read.SelectActiveFrame(FrameDimension.Time, at);
            foreach ((string how, Func<Bitmap> made) in new (string, Func<Bitmap>)[] { ("cloned", () => (Bitmap)read.Clone()), ("copied", () => new Bitmap(read)), ("a part cloned", () => read.Clone(new Rectangle(0, 0, 5, 3), read.PixelFormat)) })
            {
                using Bitmap other = made();
                Program.Tell($"from frame {at}, {how}", $"{other.PixelFormat} {Counts(other)}, properties {string.Join(',', other.PropertyIdList.Select(each => $"{each:X}"))} {Pixels(other)}, the next {Tried(() => { other.SelectActiveFrame(FrameDimension.Time, 1); return Pixels(other); })}");
            }
            foreach (ImageFormat format in new[] { ImageFormat.Gif, ImageFormat.Png, ImageFormat.Bmp })
            {
                using MemoryStream into = new();
                string saved = Tried(() => { read.Save(into, format); return "saved"; });
                into.Position = 0;
                using Image? back = into.Length > 0 ? Image.FromStream(into) : null;
                Program.Tell($"from frame {at}, saved as {format}", $"{saved} {(into.ToArray().AsSpan().SequenceEqual(file) ? "the very file" : "another file")} {(back is null ? "nothing" : $"{Counts(back)} {Pixels((Bitmap)back)}")}");
            }
            using Bitmap onto = new(8, 6);
            using (Graphics g = Graphics.FromImage(onto))
            {
                g.DrawImage(read, 1, 1, Across, Down);
            }
            Program.Tell($"from frame {at}, drawn", Pixels(onto));
            Program.Tell($"from frame {at}, drawn on", Tried(() => { using Graphics g = Graphics.FromImage(read); return "a graphics"; }));
            Program.Tell($"from frame {at}, a pixel set", Tried(() => { read.SetPixel(0, 0, Color.White); return Pixels(read); }));
            using (MemoryStream into = new())
            {
                Program.Tell($"from frame {at}, a pixel set, saved as GIF", Tried(() =>
                {
                    read.Save(into, ImageFormat.Gif);
                    into.Position = 0;
                    using Bitmap back = new(into);
                    return $"{(into.ToArray().AsSpan().SequenceEqual(file) ? "the very file" : "another file")} {Counts(back)} {back.GetPixel(0, 0).ToArgb():X8}";
                }));
            }
            Program.Tell($"from frame {at}, a pixel set, another frame and back", Tried(() => { read.SelectActiveFrame(FrameDimension.Time, 1); read.SelectActiveFrame(FrameDimension.Time, at); return Pixels(read); }));
            read.SelectActiveFrame(FrameDimension.Time, at);
            read.RotateFlip(RotateFlipType.Rotate90FlipNone);
            Program.Tell($"from frame {at}, turned", $"{read.Width}x{read.Height} {read.PixelFormat} {Counts(read)} {Pixels(read)}, the next {Tried(() => { read.SelectActiveFrame(FrameDimension.Time, 1); return Pixels(read); })}");
        }
    }

    /// <summary>Pictures that are no GIF, which have a frame too.</summary>
    private static void Others()
    {
        using Bitmap made = new(3, 2);
        Program.Tell("one made: what it is", $"{Counts(made)}, by time {Tried(() => $"{made.GetFrameCount(FrameDimension.Time)}")}, chosen {Tried(() => $"{made.SelectActiveFrame(FrameDimension.Page, 0)}")}, by time {Tried(() => $"{made.SelectActiveFrame(FrameDimension.Time, 0)}")}, moves {ImageAnimator.CanAnimate(made)}");
        foreach (ImageFormat format in new[] { ImageFormat.Png, ImageFormat.Bmp, ImageFormat.Jpeg, ImageFormat.Gif })
        {
            using MemoryStream stream = new();
            made.Save(stream, format);
            stream.Position = 0;
            using Image read = Image.FromStream(stream);
            Program.Tell($"a {format}: what it is", $"{Counts(read)}, by time {Tried(() => $"{read.GetFrameCount(FrameDimension.Time)}")}, chosen {Tried(() => $"{read.SelectActiveFrame(FrameDimension.Page, 0)}")}, by time {Tried(() => $"{read.SelectActiveFrame(FrameDimension.Time, 0)}")}, another {Tried(() => $"{read.SelectActiveFrame(FrameDimension.Page, 1)}")}, moves {ImageAnimator.CanAnimate(read)}, properties {string.Join(' ', read.PropertyItems.Select(each => $"{each.Id:X}:{each.Type}:{Convert.ToHexString(each.Value.AsSpan(0, Math.Min(12, each.Len)))}"))}");
        }
    }

    /// <summary>A file that ends before its frames do.</summary>
    private static void Cut(byte[] file)
    {
        foreach (int length in new[] { file.Length - 1, file.Length - 6, file.Length - 40, file.Length / 2, 30, 13 })
        {
            Program.Tell($"cut to {length} of {file.Length}", Tried(() =>
            {
                using MemoryStream stream = new(file[..length]);
                using Bitmap read = new(stream);
                int count = read.GetFrameCount(FrameDimension.Time);
                return $"{count} frames, the last {Tried(() => { read.SelectActiveFrame(FrameDimension.Time, count - 1); return Pixels(read); })}";
            }));
        }
    }

    /// <summary>The frames ImageAnimator shows over four seconds, by which there are and whether it goes on.</summary>
    private static void Played(byte[] file)
    {
        using MemoryStream stream = new(file);
        using Bitmap read = new(stream);
        List<(char First, long At)> seen = [];
        using ManualResetEventSlim changed = new();
        ImageAnimator.Animate(read, (_, _) => changed.Set());
        System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
        while (since.ElapsedMilliseconds < 4000 && changed.Wait(3000))
        {
            changed.Reset();
            ImageAnimator.UpdateFrames(read);
            seen.Add((read.GetPixel(0, 0) is { R: 255, G: 0 } ? 'r' : read.GetPixel(0, 0) is { G: 255, R: 0 } ? 'g' : 'b', since.ElapsedMilliseconds));
        }
        ImageAnimator.StopAnimate(read, (_, _) => changed.Set());
        Program.Tell("played", $"{string.Concat(seen.Select(each => each.First).Distinct().Order())}, {(seen.Count > 12 ? "on and on" : $"{seen.Count} times")}");
    }

    private static byte[] Made(int? repeats, Frame[] frames, int ground)
    {
        // A ground below none is a file with no colors for all its frames.
        List<byte> file = [.. "GIF89a"u8, Across, 0, Down, 0, (byte)(ground < 0 ? 0x11 : 0x91), (byte)Math.Max(0, ground), 0, .. ground < 0 ? [] : Global];
        if (repeats is { } times)
        {
            file.AddRange([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, (byte)times, (byte)(times >> 8), 0]);
        }
        foreach (Frame each in frames)
        {
            if (each.HasControl)
            {
                file.AddRange([0x21, 0xF9, 4, (byte)((each.After << 2) | (each.Unseen is null ? 0 : 1)), (byte)each.Delay, (byte)(each.Delay >> 8), (byte)(each.Unseen ?? 0), 0]);
            }
            file.AddRange([0x2C, (byte)each.X, 0, (byte)each.Y, 0, (byte)each.Width, 0, (byte)each.Height, 0, (byte)((each.HasOwnColors ? 0x81 : 0) | (each.IsLaced ? 0x40 : 0)), .. each.HasOwnColors ? Local : []]);
            int[] rows = each.IsLaced ? [.. Passes(each.Height)] : [.. Enumerable.Range(0, each.Height)];
            byte[] packed = Packed([.. rows.SelectMany(y => Enumerable.Range(0, each.Width).Select(x => (byte)((x + (y * 2)) % 3 == 2 ? 3 : each.Color)))]);
            file.AddRange([2, (byte)packed.Length, .. packed, 0]);
        }
        return [.. file, 0x3B];
    }

    private static IEnumerable<int> Passes(int height) => new[] { (0, 8), (4, 8), (2, 4), (1, 2) }.SelectMany(pass => Enumerable.Range(0, height).Where(y => y >= pass.Item1 && (y - pass.Item1) % pass.Item2 == 0));

    /// <summary>Pixels of two bits with a fresh start before every second of them, so that each takes three bits and none is packed.</summary>
    private static byte[] Packed(byte[] pixels)
    {
        const int Fresh = 4, End = 5, Bits = 3;
        List<int> codes = [];
        for (int i = 0; i < pixels.Length; i++)
        {
            if (i % 2 == 0)
            {
                codes.Add(Fresh);
            }
            codes.Add(pixels[i]);
        }
        codes.Add(End);
        byte[] packed = new byte[((codes.Count * Bits) + 7) / 8];
        for (int i = 0; i < codes.Count * Bits; i++)
        {
            packed[i / 8] |= (byte)(((codes[i / Bits] >> (i % Bits)) & 1) << (i % 8));
        }
        return packed;
    }
}
