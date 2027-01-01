using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using Encoder = System.Drawing.Imaging.Encoder;

namespace Win32Asks;

/// <summary>Pictures saved: which formats there are, what a file holds then, at which quality, and what is left of the file that was there where it fails.</summary>
internal static class Saves
{
    private static readonly string Folder = Directory.CreateTempSubdirectory("saves-").FullName;

    private static readonly (string Name, ImageFormat Format)[] Formats =
    [
        ("Bmp", ImageFormat.Bmp), ("Gif", ImageFormat.Gif), ("Jpeg", ImageFormat.Jpeg), ("Png", ImageFormat.Png), ("Tiff", ImageFormat.Tiff), ("Icon", ImageFormat.Icon), ("Emf", ImageFormat.Emf),
        ("Wmf", ImageFormat.Wmf), ("Exif", ImageFormat.Exif), ("MemoryBmp", ImageFormat.MemoryBmp), ("Webp", new ImageFormat(new Guid("b96b3cb7-0728-11d3-9d7b-0000f81ef32e"))), ("Heif", new ImageFormat(new Guid("b96b3cb6-0728-11d3-9d7b-0000f81ef32e"))), ("no such", new ImageFormat(Guid.Empty)),
    ];

    private static readonly PixelFormat[] Depths = [PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb, PixelFormat.Format24bppRgb];

    public static void Ask()
    {
        foreach ((string kind, ImageCodecInfo[] codecs) in new[] { ("encoder", ImageCodecInfo.GetImageEncoders()), ("decoder", ImageCodecInfo.GetImageDecoders()) })
        {
            Program.Tell($"{kind}s", string.Join(", ", codecs.Select(each => each.FormatDescription)));
            foreach (ImageCodecInfo each in codecs)
            {
                Program.Tell($"{kind} {each.FormatDescription}", $"{each.CodecName}, {each.FilenameExtension}, {each.MimeType}, {each.Clsid}, {each.FormatID}, {each.Flags}, version {each.Version}");
            }
        }
        AskFormats();
        AskFailures();
        AskQuality();
        AskColors();
        Directory.Delete(Folder, recursive: true);
    }

    private static void AskFormats()
    {
        foreach ((string name, ImageFormat format) in Formats)
        {
            foreach (PixelFormat depth in Depths)
            {
                using Bitmap picture = Made(depth);
                string file = Path.Combine(Folder, "made.bin");
                File.WriteAllText(file, "what was there");
                Program.Tell($"saved as {name} from {depth}", $"{Tried(() => picture.Save(file, format))}: {Held(file)}");
                using MemoryStream stream = new();
                Program.Tell($"saved as {name} from {depth} to a stream", $"{Tried(() => picture.Save(stream, format))}: {Shape(stream.ToArray())}");
            }
        }
        foreach (string ending in new[] { "bmp", "gif", "jpg", "png", "tif", "ico", "txt", "" })
        {
            using Bitmap picture = Made(PixelFormat.Format32bppArgb);
            string file = Path.Combine(Folder, ending.Length == 0 ? "named" : $"named.{ending}");
            Program.Tell($"saved to a name ending in '{ending}', no format said", $"{Tried(() => picture.Save(file))}: {Held(file)}");
        }
    }

    private static void AskFailures()
    {
        using Bitmap picture = Made(PixelFormat.Format32bppArgb);
        string held = Path.Combine(Folder, "held.png"), kept = Path.Combine(Folder, "kept.png"), own = Path.Combine(Folder, "own.png");
        foreach (string file in new[] { held, kept })
        {
            File.WriteAllText(file, "what was there");
        }
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Program.Tell("saved over a file somebody reads", Tried(() => picture.Save(held, ImageFormat.Png)));
        }
        Program.Tell("and what is left of it", Held(held));
        File.SetAttributes(kept, FileAttributes.ReadOnly);
        Program.Tell("saved over one that is only to be read", $"{Tried(() => picture.Save(kept, ImageFormat.Png))}: {Held(kept)}");
        File.SetAttributes(kept, FileAttributes.Normal);
        Program.Tell("saved into a folder there is none of", Tried(() => picture.Save(Path.Combine(Folder, "none", "made.png"), ImageFormat.Png)));
        picture.Save(own, ImageFormat.Png);
        using (Bitmap read = new(own))
        {
            Program.Tell("saved over the file it was read from", $"{Tried(() => read.Save(own, ImageFormat.Png))}: {Held(own)}");
            Program.Tell("the same, as another format", $"{Tried(() => read.Save(own, ImageFormat.Bmp))}: {Held(own)}");
        }
        string over = Path.Combine(Folder, "over.bin");
        File.WriteAllText(over, "what was there");
        ImageCodecInfo png = ImageCodecInfo.GetImageEncoders().First(each => each.FormatID == ImageFormat.Png.Guid);
        typeof(ImageCodecInfo).GetProperty(nameof(ImageCodecInfo.Clsid))!.SetValue(png, Guid.NewGuid());
        Program.Tell("saved by an encoder there is none of", $"{Tried(() => picture.Save(over, png, null))}: {Held(over)}");
    }

    private static void AskQuality()
    {
        using Bitmap picture = Made(PixelFormat.Format24bppRgb);
        ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(each => each.FormatID == ImageFormat.Jpeg.Guid);
        Program.Tell("a JPEG with no quality said", Shape(Saved(picture, jpeg, null)));
        foreach (long quality in new long[] { 0, 1, 10, 25, 50, 75, 90, 95, 100, 101, 255, -1 })
        {
            Program.Tell($"a JPEG of quality {quality}", Shape(Saved(picture, jpeg, new EncoderParameter(Encoder.Quality, quality))));
        }
        Program.Tell("a JPEG whose quality is a byte", Shape(Saved(picture, jpeg, new EncoderParameter(Encoder.Quality, (byte)50))));
        Program.Tell("a JPEG whose quality is a short", Shape(Saved(picture, jpeg, new EncoderParameter(Encoder.Quality, (short)50))));
        Program.Tell("a JPEG with a compression said", Shape(Saved(picture, jpeg, new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionLZW))));
        Program.Tell("a JPEG turned as it is saved", Shape(Saved(picture, jpeg, new EncoderParameter(Encoder.Transformation, (long)EncoderValue.TransformRotate90))));
        foreach (string name in new[] { "PNG", "BMP", "GIF" })
        {
            ImageCodecInfo other = ImageCodecInfo.GetImageEncoders().First(each => each.FormatDescription == name);
            Program.Tell($"a {name} with a quality said", Shape(Saved(picture, other, new EncoderParameter(Encoder.Quality, 10L))));
            Program.Tell($"a {name} of 8 bits a color said", Shape(Saved(picture, other, new EncoderParameter(Encoder.ColorDepth, 8L))));
        }
        if (Array.Find(ImageCodecInfo.GetImageEncoders(), each => each.FormatID == ImageFormat.Tiff.Guid) is { } tiff)
        {
            foreach (EncoderValue how in new[] { EncoderValue.CompressionNone, EncoderValue.CompressionLZW, EncoderValue.CompressionRle, EncoderValue.CompressionCCITT4 })
            {
                Program.Tell($"a TIFF with {how}", Shape(Saved(picture, tiff, new EncoderParameter(Encoder.Compression, (long)how))));
            }
        }
    }

    /// <summary>The colors a picture of few, and one of many, come back with from a GIF, and where it lets through.</summary>
    private static void AskColors()
    {
        using Bitmap few = new(16, 4, PixelFormat.Format32bppArgb), many = new(64, 64, PixelFormat.Format24bppRgb);
        Color[] colors = [Color.Red, Color.FromArgb(10, 20, 30), Color.Transparent, Color.FromArgb(128, 0, 0, 255), Color.White, Color.Black, Color.FromArgb(200, 201, 202), Color.FromArgb(1, 0, 255, 0)];
        for (int x = 0; x < few.Width; x++)
        {
            for (int y = 0; y < few.Height; y++)
            {
                few.SetPixel(x, y, colors[x / 2]);
            }
        }
        for (int x = 0; x < many.Width; x++)
        {
            for (int y = 0; y < many.Height; y++)
            {
                many.SetPixel(x, y, Color.FromArgb(x * 4, y * 4, 255 - (x * 2) - y));
            }
        }
        foreach ((string name, ImageFormat format) in Formats.Take(5))
        {
            using MemoryStream stream = new();
            if (Tried(() => few.Save(stream, format)) is var came && came != "fine")
            {
                Program.Tell($"few colors back from {name}", came);
                continue;
            }
            using Bitmap back = new(stream);
            Program.Tell($"few colors back from {name}", string.Join(' ', Enumerable.Range(0, 8).Select(at => $"{back.GetPixel(at * 2, 1).ToArgb():X8}")));
            using MemoryStream wide = new();
            many.Save(wide, format);
            using Bitmap of = new(wide);
            (int most, long all) = (0, 0);
            for (int x = 0; x < many.Width; x++)
            {
                for (int y = 0; y < many.Height; y++)
                {
                    (Color was, Color now) = (many.GetPixel(x, y), of.GetPixel(x, y));
                    int off = Math.Max(Math.Abs(was.R - now.R), Math.Max(Math.Abs(was.G - now.G), Math.Abs(was.B - now.B)));
                    (most, all) = (Math.Max(most, off), all + off);
                }
            }
            Program.Tell($"many colors back from {name}, how far off", $"at most {most}, {all / (many.Width * many.Height)} each");
        }
    }

    private static byte[] Saved(Bitmap picture, ImageCodecInfo codec, EncoderParameter? said)
    {
        using MemoryStream stream = new();
        using EncoderParameters? all = said is null ? null : new EncoderParameters(1);
        if (said is not null)
        {
            all!.Param[0] = said;
        }
        string came = Tried(() => picture.Save(stream, codec, all));
        return came == "fine" ? stream.ToArray() : Encoding.UTF8.GetBytes(came);
    }

    private static Bitmap Made(PixelFormat depth)
    {
        Bitmap made = new(40, 24, depth);
        made.SetResolution(120, 120);
        using Graphics graphics = Graphics.FromImage(made);
        using LinearGradientBrush fill = new(new Rectangle(0, 0, 40, 24), Color.Orange, Color.Navy, 30f);
        graphics.FillRectangle(fill, 0, 0, 40, 24);
        return made;
    }

    internal static string Tried(Action does)
    {
        try
        {
            does();
            return "fine";
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or ArgumentException or IOException or NotSupportedException or InvalidOperationException or UnauthorizedAccessException)
        {
            return $"{e.GetType().Name} {e.Message.Replace('\n', ' ').Replace("\r", string.Empty, StringComparison.Ordinal).Replace(Folder, "FOLDER", StringComparison.Ordinal).Replace('\\', '/')}";
        }
    }

    private static string Held(string file)
    {
        if (!File.Exists(file))
        {
            return "no file";
        }
        using FileStream read = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        byte[] held = new byte[read.Length];
        read.ReadExactly(held);
        return Shape(held);
    }

    /// <summary>What a file is by its own bytes: its kind, size, colors and the rest that its format says.</summary>
    private static string Shape(byte[] file) => file switch
    {
        [] => "nothing",
        [(byte)'B', (byte)'M', ..] => $"BMP of {file.Length}, header {Int(file, 14)}, {Int(file, 18)}x{Int(file, 22)}, {BitConverter.ToInt16(file, 28)} bits, compression {Int(file, 30)}, {Int(file, 38)}x{Int(file, 42)} a meter, pixels at {Int(file, 10)}",
        [(byte)'G', (byte)'I', (byte)'F', ..] => Gif(file),
        [0x89, (byte)'P', ..] => Png(file),
        [0xFF, 0xD8, ..] => Jpeg(file),
        [(byte)'I', (byte)'I', 42, 0, ..] => Tiff(file),
        [0, 0, 1, 0, ..] => $"icon of {file.Length}",
        _ when file.All(each => each is >= 32 and < 127) => $"'{Encoding.ASCII.GetString(file)}'",
        _ => $"{file.Length} bytes from {Convert.ToHexString(file.AsSpan(0, Math.Min(8, file.Length)))}",
    };

    private static int Int(byte[] file, int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));

    private static string Gif(byte[] file)
    {
        int packed = file[10], colors = (packed & 0x80) != 0 ? 2 << (packed & 7) : 0, at = 13 + (3 * colors);
        StringBuilder told = new($"{Encoding.ASCII.GetString(file, 0, 6)}, {BitConverter.ToInt16(file, 6)}x{BitConverter.ToInt16(file, 8)}, {colors} colors, packed {packed:X2}, ground {file[11]}, aspect {file[12]}");
        while (at < file.Length && file[at] == 0x21)
        {
            told.Append(CultureInfo.InvariantCulture, $", extension {file[at + 1]:X2} {Convert.ToHexString(file.AsSpan(at + 2, Math.Min(6, file.Length - at - 2)))}");
            for (at += 2; file[at] != 0; at += file[at] + 1)
            {
            }
            at++;
        }
        return told.Append(CultureInfo.InvariantCulture, $", then {file[at]:X2} packed {file[at + 9]:X2}").ToString();
    }

    private static string Png(byte[] file)
    {
        // Its size and kind and its resolution; what else a writer puts in says nothing of the picture.
        List<string> chunks = [];
        for (int at = 8; at + 8 <= file.Length; at += BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at)) + 12)
        {
            if (Encoding.ASCII.GetString(file, at + 4, 4) is "IHDR" or "pHYs")
            {
                chunks.Add($"{Encoding.ASCII.GetString(file, at + 4, 4)} {Convert.ToHexString(file.AsSpan(at + 8, BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at))))}");
            }
        }
        return $"PNG {string.Join(", ", chunks)}";
    }

    /// <summary>A JPEG by its tables of quantities, which its quality makes, and how finely its colors are kept.</summary>
    private static string Jpeg(byte[] file)
    {
        StringBuilder told = new("JPEG");
        for (int at = 2; at + 4 < file.Length && file[at] == 0xFF && file[at + 1] != 0xDA; at += 2 + BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 2)))
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 2));
            ReadOnlySpan<byte> data = file.AsSpan(at + 4, length - 2);
            told.Append(file[at + 1] switch
            {
                0xDB => $", table {data[0]:X2} {string.Join('-', data.Slice(1, 8).ToArray())} sum {data[1..].ToArray().Sum(each => each)}",
                0xE0 => $", JFIF {Convert.ToHexString(data)}", 0xC0 or 0xC2 => $", frame {file[at + 1]:X2} {Convert.ToHexString(data)}", 0xC4 => string.Empty, _ => $", {file[at + 1]:X2} of {length}",
            });
        }
        return told.ToString();
    }

    private static string Tiff(byte[] file)
    {
        int at = Int(file, 4), count = BitConverter.ToUInt16(file, at);
        IEnumerable<string> tags = Enumerable.Range(0, count).Select(each => at + 2 + (each * 12)).Select(from => $"{BitConverter.ToUInt16(file, from)}:{BitConverter.ToUInt16(file, from + 2)}x{Int(file, from + 4)}"
            + (BitConverter.ToUInt16(file, from) is 273 or 279 or 282 or 283 or 258 ? string.Empty : $"={Int(file, from + 8)}"));
        return $"TIFF {string.Join(' ', tags)}";
    }
}
