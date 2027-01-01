using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s encoders and decoders, listed as it lists them, and pictures saved through them.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class CodecCalls
{
    /// <summary>The bytes of one codec's description (ImageCodecInfo), and where its names begin in it.</summary>
    private const int Described = 104, NamesAt = 32, NumbersAt = 72;

    private sealed record Codec(string Name, Guid Class, Guid Format, string Extensions, string Mime, bool Writes = true);

    private static readonly Codec[] Known =
    [
        new("BMP", new("557cf400-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Bmp, "*.BMP;*.DIB;*.RLE", "image/bmp"),
        new("JPEG", new("557cf401-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Jpeg, "*.JPG;*.JPEG;*.JPE;*.JFIF", "image/jpeg"),
        new("GIF", new("557cf402-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Gif, "*.GIF", "image/gif"),
        new("PNG", new("557cf406-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Png, "*.PNG", "image/png"),
        new("ICO", new("557cf407-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Icon, "*.ICO", "image/x-icon", Writes: false),
    ];

    private static string[] NamesOf(Codec codec) => [$"Built-in {codec.Name} Codec", codec.Name, codec.Extensions, codec.Mime];

    private static readonly Codec[] Writers = [.. Known.Where(each => each.Writes)];

    private static int Size(Codec[] codecs, uint* count, uint* size)
    {
        (*count, *size) = ((uint)codecs.Length, (uint)codecs.Sum(codec => Described + NamesOf(codec).Sum(name => (name.Length + 1) * sizeof(char))));
        return Ok;
    }

    /// <summary>Each codec's description in turn, then the words they point to.</summary>
    private static int List(Codec[] codecs, byte* into)
    {
        char* words = (char*)(into + (codecs.Length * Described));
        for (int i = 0; i < codecs.Length; i++)
        {
            const uint Reads = 2, Writes = 1, Bitmaps = 4, BuiltIn = 0x10000;
            byte* at = into + (i * Described);
            new Span<byte>(at, Described).Clear();
            (((Guid*)at)[0], ((Guid*)at)[1]) = (codecs[i].Class, codecs[i].Format);
            nint* names = (nint*)(at + NamesAt);
            // Its name, its library's (none), then its format's, its extensions and its kind.
            foreach ((string name, int slot) in NamesOf(codecs[i]).Zip([0, 2, 3, 4]))
            {
                names[slot] = (nint)words;
                name.CopyTo(new Span<char>(words, name.Length));
                words[name.Length] = '\0';
                words += name.Length + 1;
            }
            (((uint*)(at + NumbersAt))[0], ((uint*)(at + NumbersAt))[1]) = (Reads | (codecs[i].Writes ? Writes : 0) | Bitmaps | BuiltIn, 1);
        }
        return Ok;
    }

    public static int GdipGetImageEncodersSize(uint* count, uint* size) => Size(Writers, count, size);
    public static int GdipGetImageDecodersSize(uint* count, uint* size) => Size(Known, count, size);
    public static int GdipGetImageEncoders(uint count, uint size, byte* into) => List(Writers, into);
    public static int GdipGetImageDecoders(uint count, uint size, byte* into) => List(Known, into);

    /// <summary>A picture as the file an encoder writes, as large as the program made it, however fine it was drawn, but a designer's
    /// own frame (<see cref="FormsScreen.SavesFine"/>).</summary>
    private static byte[] Encoded(GpImage image, Guid encoder, EncoderAsked asked)
    {
        Codec codec = Array.Find(Known, each => each.Class == encoder && each.Writes) ?? throw new ErrorAnsweredException($"no encoder is {encoder}", FileNotFound);
        if (codec.Format == FileFormat.Gif && image.Moving is { } frames)
        {
            // All its frames, as Windows does it: the file it was read from, whatever was drawn on one since.
            return frames.File;
        }
        bool isOwn = image.Recorded is null && (image.Surface.Scale == 1 ? !image.HasRows : FormsScreen.SavesFine);
        SKBitmap pixels = isOwn ? image.Surface.Bitmap : image.HasRows ? Exact(image) : image.Recorded is null ? image.Surface.Reduced() : image.Pixels;
        try
        {
            return codec.Format == FileFormat.Bmp ? Bmp(pixels, image) : codec.Format == FileFormat.Gif ? GifFile.Write(PixelRows.Part(pixels, 0, 0, pixels.Width, pixels.Height), pixels.Width, pixels.Height)
                : codec.Format == FileFormat.Jpeg ? Jpeg(pixels, image, asked.Quality) : Png(pixels, image);
        }
        finally
        {
            if (!isOwn)
            {
                pixels.Dispose();
            }
        }
    }

    /// <summary>Its pixels by its own rows, where those that show nothing have a color: the white around a PNG's picture.</summary>
    private static SKBitmap Exact(GpImage image)
    {
        SKBitmap made = new(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        PictureRows rows = image.Rows;
        PixelRows.Fill(made, (y, row) => rows.Colors(0, y, row));
        return made;
    }

    private static NotSupportedException TooLarge(SKBitmap pixels, string kind) => new($"no {kind} is made of a picture of {pixels.Width} by {pixels.Height}");

    /// <summary>One whose format has room for how solid it is says so, even where every pixel is.</summary>
    private static byte[] Png(SKBitmap pixels, GpImage image)
    {
        using SKPixmap held = pixels.PeekPixels();
        using SKPixmap told = new(held.Info.WithAlphaType(image.Format == PixelFormat.Rgb24 ? SKAlphaType.Opaque : pixels.AlphaType == SKAlphaType.Unpremul ? SKAlphaType.Unpremul : SKAlphaType.Premul), held.GetPixels(), held.RowBytes);
        // Options made empty pack nothing: a photo was as large as its pixels.
        using SKData data = told.Encode(SKPngEncoderOptions.Default) ?? throw TooLarge(pixels, "PNG");
        return Resolution.Into(data.ToArray(), image.DpiX, image.DpiY);
    }

    /// <summary>One has no room for how solid its pixels are: each keeps the color it has, and not that color thinned.</summary>
    private static byte[] Jpeg(SKBitmap pixels, GpImage image, int quality)
    {
        using SKBitmap solid = new(pixels.Info.WithAlphaType(SKAlphaType.Opaque));
        uint[] colors = PixelRows.Part(pixels, 0, 0, pixels.Width, pixels.Height);
        PixelRows.Fill(solid, (y, row) =>
        {
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = colors[(y * row.Length) + x] | 0xFF000000;
            }
        });
        using SKPixmap held = solid.PeekPixels();
        using SKData data = held.Encode(new SKJpegEncoderOptions(quality)) ?? throw TooLarge(pixels, "JPEG");
        return Resolution.IntoJpeg(data.ToArray(), image.DpiX, image.DpiY);
    }

    /// <summary>A picture as a BMP of 24 or 32 bits a pixel, its lowest row first.</summary>
    private static byte[] Bmp(SKBitmap pixels, GpImage image)
    {
        const int FileHeader = 14;
        const float InchesToMeter = 39.3701f;
        int bits = image.Format == PixelFormat.Rgb24 ? 24 : 32, stride = Dib.StrideOf(pixels.Width, bits), head = FileHeader + (int)BitmapHeader.Length;
        byte[] file = new byte[head + (stride * pixels.Height)];
        using (BinaryWriter writer = new(new MemoryStream(file), Encoding.ASCII))
        {
            writer.Write("BM"u8);
            writer.Write(file.Length);
            writer.Write(0);
            writer.Write(head);
            writer.Write(BitmapHeader.Length);
            writer.Write(pixels.Width);
            writer.Write(pixels.Height);
            writer.Write((short)1);
            writer.Write((short)bits);
            writer.Write(0);
            writer.Write(stride * pixels.Height);
            writer.Write((int)MathF.Round(image.DpiX * InchesToMeter));
            writer.Write((int)MathF.Round(image.DpiY * InchesToMeter));
            writer.Write(0L);
        }
        fixed (byte* rows = file.AsSpan(head))
        {
            PixelRows.Give(pixels, new SKRectI(0, 0, pixels.Width, pixels.Height), bits / 8, SKAlphaType.Unpremul, rows + (stride * (pixels.Height - 1)), -stride);
        }
        return file;
    }

    /// <summary>The picture is whole before its file is touched, which is then put in the other's place: one that fails leaves what was there.</summary>
    public static int GdipSaveImageToFile(nint image, char* file, Guid* encoder, nint parameters)
    {
        string place = Answers.PathInto(new string(file));
        byte[] made = Encoded(I(image), *encoder, EncoderAsked.Of(parameters));
        if (File.Exists(place))
        {
            // One that is only to be read, or that somebody holds, is refused as on Windows.
            new FileStream(place, FileMode.Open, FileAccess.Write, FileShare.None).Dispose();
        }
        SharedFiles.Write(place, made, isPersons: false);
        if (Path.GetExtension(place).ToUpperInvariant() is ".TIF" or ".TIFF")
        {
            Failures.Tell("no TIFF can be written yet: a picture saved as one is another kind of file, as the encoder chosen writes it");
        }
        return Ok;
    }

    public static int GdipSaveImageToStream(nint image, nint stream, Guid* encoder, nint parameters)
    {
        ComStream.Write(stream, Encoded(I(image), *encoder, EncoderAsked.Of(parameters)));
        return Ok;
    }
}

/// <summary>What a program asks of an encoder (EncoderParameters).</summary>
internal readonly unsafe record struct EncoderAsked(int Quality)
{
    /// <summary>What GDI+ writes a JPEG at where nobody says.</summary>
    private const int Usual = 90;

    private static readonly Guid OfQuality = new("1d5be4b5-fa4a-452d-9cdd-5db35105e7eb"), OfCompression = new("e09d739d-ccd4-44ee-8eba-3fbf8be4fc58"), OfDepth = new("66087055-ad66-4c7c-9a18-38a2310b8337"),
        OfTurning = new("8d0eb2d1-a58e-4ea8-aa14-108074b7b6f9");

    [StructLayout(LayoutKind.Sequential)]
    private struct Parameter
    {
        public Guid Kind;
        public uint Count, Type;
        public nint Value;
    }

    public static EncoderAsked Of(nint parameters)
    {
        const uint Long = 4;
        int quality = Usual;
        for (int i = 0; parameters != 0 && i < *(uint*)parameters; i++)
        {
            Parameter asked = ((Parameter*)(parameters + sizeof(nint)))[i];
            if (asked.Kind == OfQuality)
            {
                quality = asked is { Type: Long, Count: > 0, Value: not 0 } ? Math.Clamp(*(int*)asked.Value, 0, 100) : throw new ErrorAnsweredException("a quality is a long", InvalidParameter);
            }
            else if (asked.Kind == OfTurning)
            {
                Failures.Tell("no JPEG is turned as it is saved: turn the picture before (Image.RotateFlip)");
                throw new ErrorAnsweredException("a picture is not turned as it is saved", InvalidParameter);
            }
            else if (asked.Kind != OfCompression && asked.Kind != OfDepth)
            {
                // The other two say nothing to these formats on Windows either.
                Failures.Tell($"a picture is saved without what the program asks of its encoder by {asked.Kind}");
            }
        }
        return new EncoderAsked(quality);
    }
}

/// <summary>A COM stream (IStream) read from its start or written to, its calls by their places in its table.</summary>
internal static unsafe class ComStream
{
    private const int ReadAt = 3, WriteAt = 4, SeekAt = 5, Piece = 65536;

    public static byte[] Read(nint stream)
    {
        nint* calls = *(nint**)stream;
        ((delegate* unmanaged<nint, long, uint, ulong*, int>)calls[SeekAt])(stream, 0, 0, null);
        using MemoryStream all = new();
        byte[] piece = new byte[Piece];
        while (true)
        {
            uint read = 0;
            fixed (byte* into = piece)
            {
                int got = ((delegate* unmanaged<nint, void*, uint, uint*, int>)calls[ReadAt])(stream, into, Piece, &read);
                if (got < 0 || read == 0)
                {
                    return all.ToArray();
                }
            }
            all.Write(piece, 0, (int)read);
        }
    }

    public static void Write(nint stream, ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            uint written = 0;
            fixed (byte* from = data)
            {
                int got = ((delegate* unmanaged<nint, void*, uint, uint*, int>)(*(nint**)stream)[WriteAt])(stream, from, (uint)data.Length, &written);
                if (got < 0 || written == 0)
                {
                    throw new IOException($"a stream took no more of a picture: 0x{got:X8}");
                }
            }
            data = data[(int)written..];
        }
    }
}
