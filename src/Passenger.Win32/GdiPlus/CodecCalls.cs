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

    private const int Quality = 90;

    private sealed record Codec(string Name, Guid Class, Guid Format, string Extensions, string Mime);

    private static readonly Codec[] Known =
    [
        new("BMP", new("557cf400-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Bmp, "*.BMP;*.DIB;*.RLE", "image/bmp"),
        new("JPEG", new("557cf401-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Jpeg, "*.JPG;*.JPEG;*.JPE;*.JFIF", "image/jpeg"),
        new("GIF", new("557cf402-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Gif, "*.GIF", "image/gif"),
        new("PNG", new("557cf406-1a04-11d3-9a73-0000f81ef32e"), FileFormat.Png, "*.PNG", "image/png"),
    ];

    private static string[] NamesOf(Codec codec) => [$"Built-in {codec.Name} Codec", codec.Name, codec.Extensions, codec.Mime];

    private static int Size(uint* count, uint* size)
    {
        (*count, *size) = ((uint)Known.Length, (uint)Known.Sum(codec => Described + NamesOf(codec).Sum(name => (name.Length + 1) * sizeof(char))));
        return Ok;
    }

    /// <summary>Each codec's description in turn, then the words they point to.</summary>
    private static int List(byte* into)
    {
        char* words = (char*)(into + (Known.Length * Described));
        for (int i = 0; i < Known.Length; i++)
        {
            const uint Reads = 2, Writes = 1, Bitmaps = 4, BuiltIn = 0x10000;
            byte* at = into + (i * Described);
            new Span<byte>(at, Described).Clear();
            (((Guid*)at)[0], ((Guid*)at)[1]) = (Known[i].Class, Known[i].Format);
            nint* names = (nint*)(at + NamesAt);
            // Its name, its library's (none), then its format's, its extensions and its kind.
            foreach ((string name, int slot) in NamesOf(Known[i]).Zip([0, 2, 3, 4]))
            {
                names[slot] = (nint)words;
                name.CopyTo(new Span<char>(words, name.Length));
                words[name.Length] = '\0';
                words += name.Length + 1;
            }
            (((uint*)(at + NumbersAt))[0], ((uint*)(at + NumbersAt))[1]) = (Reads | Writes | Bitmaps | BuiltIn, 1);
        }
        return Ok;
    }

    public static int GdipGetImageEncodersSize(uint* count, uint* size) => Size(count, size);
    public static int GdipGetImageDecodersSize(uint* count, uint* size) => Size(count, size);
    public static int GdipGetImageEncoders(uint count, uint size, byte* into) => List(into);
    public static int GdipGetImageDecoders(uint count, uint size, byte* into) => List(into);

    private static byte[] Encoded(nint image, Guid encoder)
    {
        Codec codec = Known.FirstOrDefault(each => each.Class == encoder) ?? throw new NotSupportedException($"no encoder is {encoder}");
        if (codec.Format == FileFormat.Bmp)
        {
            return Bmp(I(image));
        }
        if (codec.Format == FileFormat.Gif)
        {
            throw new NotSupportedException("a GIF cannot be written");
        }
        // As finely as it was drawn: more pixels than its units where that is finer.
        using SKImage made = SKImage.FromBitmap(I(image).Surface.Bitmap);
        using SKData data = made.Encode(codec.Format == FileFormat.Jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, Quality);
        return codec.Format == FileFormat.Jpeg ? data.ToArray() : Resolution.Into(data.ToArray(), I(image).DpiX, I(image).DpiY);
    }

    /// <summary>A picture as a BMP of 32 bits a pixel, its lowest row first.</summary>
    private static byte[] Bmp(GpImage image)
    {
        const int FileHeader = 14, Bits = 32;
        const float InchesToMeter = 39.3701f;
        int rows = image.Width * image.Height * (Bits / 8);
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, Encoding.ASCII);
        writer.Write("BM"u8);
        writer.Write(FileHeader + (int)BitmapHeader.Length + rows);
        writer.Write(0);
        writer.Write(FileHeader + (int)BitmapHeader.Length);
        writer.Write(BitmapHeader.Length);
        writer.Write(image.Width);
        writer.Write(image.Height);
        writer.Write((short)1);
        writer.Write((short)Bits);
        writer.Write(0);
        writer.Write(rows);
        writer.Write((int)MathF.Round(image.DpiX * InchesToMeter));
        writer.Write((int)MathF.Round(image.DpiY * InchesToMeter));
        writer.Write(0L);
        for (int y = image.Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < image.Width; x++)
            {
                writer.Write((uint)image.Surface.Plain.GetPixel(x, y));
            }
        }
        writer.Flush();
        return stream.ToArray();
    }

    public static int GdipSaveImageToFile(nint image, char* file, Guid* encoder, nint parameters)
    {
        using FileStream into = File.Create(Answers.PathAt(new string(file)));
        into.Write(Encoded(image, *encoder));
        return Ok;
    }

    public static int GdipSaveImageToStream(nint image, nint stream, Guid* encoder, nint parameters)
    {
        ComStream.Write(stream, Encoded(image, *encoder));
        return Ok;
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
