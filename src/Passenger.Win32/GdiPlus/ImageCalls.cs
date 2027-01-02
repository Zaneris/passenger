using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s pictures: read, made, cut, turned, and their pixels handed over.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class ImageCalls
{
    /// <summary>One made of no pixels is to be drawn on, as finely as the windows are; one of the program's lies in the program's memory, and shows what comes there later.</summary>
    public static int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, byte* scan, nint* bitmap)
    {
        if (w <= 0 || h <= 0 || !PixelFormat.IsOne(format))
        {
            return InvalidParameter;
        }
        if (scan == null && PixelFormat.IsDrawnOn(format))
        {
            Surface surface = Surface.Of(w, h, Screen.Scale, PixelFormat.IsOpaque(format));
            surface.Bitmap.Erase(surface.IsOpaque ? SKColors.Black : SKColors.Transparent);
            return Made(new GpImage(surface) { Format = format }, bitmap);
        }
        return Made(new GpImage(scan == null ? new PictureRows(w, h, format) : new PictureRows(w, h, format, stride, scan)), bitmap);
    }

    public static int GdipCreateBitmapFromGraphics(int w, int h, nint g, nint* bitmap) => Made(new GpImage(Surface.Of(w, h, Screen.Scale, opaque: false)) { Format = PixelFormat.PremultipliedArgb32 }, bitmap);

    public static int GdipCreateBitmapFromHBITMAP(nint handle, nint palette, nint* bitmap)
    {
        GdiBitmap from = Of<GdiBitmap>(handle);
        if (from.Rows is { } own)
        {
            // Of the depth it has, its colors' very numbers kept, by which a program that locks its bits reads them.
            from.Settle();
            return Made(new GpImage(own.Copy()) { IsOfGdi = true }, bitmap);
        }
        if (from.BitCount != 32)
        {
            return from.BitCount == 1 ? Made(new GpImage(BlackAndWhite(from)) { IsOfGdi = true }, bitmap) : GenericError;
        }
        if (from.Colors32 is not { } colors)
        {
            return Made(new GpImage(Upright(from)) { Format = PixelFormat.Rgb32, IsOfGdi = true }, bitmap);
        }
        // How solid each is stays in the byte the format has no use for, by which .NET finds that the picture has any.
        PictureRows rows = new(from.Surface.Width, from.Surface.Height, PixelFormat.Rgb32);
        for (int y = 0; y < rows.Height; y++)
        {
            rows.Set(0, y, colors.AsSpan(y * rows.Width, rows.Width));
        }
        return Made(new GpImage(rows) { IsOfGdi = true }, bitmap);
    }

    private static PictureRows BlackAndWhite(GdiBitmap from)
    {
        PictureRows rows = new(from.Surface.Width, from.Surface.Height, PixelFormat.Indexed1) { Palette = [0xFF000000, 0xFFFFFFFF] };
        PixelRows.Read(Upright(from).Bitmap, (y, pixels) => rows.Set(0, y, pixels));
        return rows;
    }

    /// <summary>A copy of a picture of GDI's, its first row uppermost whichever way that keeps them.</summary>
    internal static Surface Upright(GdiBitmap from)
    {
        from.Read();
        Surface copy = Surface.Of(from.Surface.Width, from.Surface.Height, 1, opaque: true);
        using SKImage whole = SKImage.FromBitmap(from.Surface.Bitmap);
        copy.Draw(null, 0, 0, canvas =>
        {
            if (from.Surface.IsBottomUp)
            {
                canvas.Translate(0, copy.Height);
                canvas.Scale(1, -1);
            }
            canvas.DrawImage(whole, new SKRect(0, 0, copy.Width, copy.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        });
        return copy;
    }

    public static int GdipCreateHBITMAPFromBitmap(nint image, nint* handle, uint background)
    {
        Surface surface = Surface.Of(I(image).Width, I(image).Height, 1, opaque: true);
        surface.Canvas.Clear(new SKColor(background | 0xFF000000));
        surface.Lay(I(image).Surface.Plain, 0, 0);
        return Give(handle, Handles.Add(new GdiBitmap(surface).Seen(PixelFormat.IsOpaque(I(image).Format) ? null : SeenThrough(surface.Bitmap, I(image).Surface.Plain))));
    }

    /// <summary>A picture's colors as they are over a ground, each as solid as the picture is there: what an image list keeps of
    /// one.</summary>
    private static SKBitmap SeenThrough(SKBitmap over, SKBitmap picture)
    {
        SKBitmap seen = GdiIcon.Blank(picture.Width, picture.Height);
        uint[] solid = new uint[picture.Width * picture.Height];
        PixelRows.Read(picture, (y, pixels) => pixels.CopyTo(solid.AsSpan(y * picture.Width)));
        uint[] colors = new uint[over.Width * over.Height];
        PixelRows.Read(over, (y, pixels) => pixels.CopyTo(colors.AsSpan(y * over.Width)));
        PixelRows.Fill(seen, (y, pixels) =>
        {
            for (int x = 0; x < pixels.Length; x++)
            {
                pixels[x] = (colors[(y * over.Width) + x] & 0xFFFFFF) | (solid[(y * picture.Width) + x] & 0xFF000000);
            }
        });
        return seen;
    }

    /// <summary>An icon file of its last picture alone, whatever the sizes and depths of those before it, which is the one Windows
    /// reads as an image; any other file as it is.</summary>
    private static byte[] LastOfIcon(byte[] data)
    {
        const int Head = 6, Entry = 16, SizeAt = 8, OffsetAt = 12;
        if (data.Length < Head + Entry || data.AsSpan(0, 4) is not [0, 0, 1, 0] || BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4)) is not (> 1 and var count) || data.Length < Head + (count * Entry))
        {
            return data;
        }
        ReadOnlySpan<byte> last = data.AsSpan(Head + ((count - 1) * Entry), Entry);
        (uint size, uint from) = (BinaryPrimitives.ReadUInt32LittleEndian(last[SizeAt..]), BinaryPrimitives.ReadUInt32LittleEndian(last[OffsetAt..]));
        if (from + (ulong)size > (ulong)data.Length)
        {
            return data;
        }
        byte[] alone = [0, 0, 1, 0, 1, 0, .. last, .. data.AsSpan((int)from, (int)size)];
        BinaryPrimitives.WriteUInt32LittleEndian(alone.AsSpan(Head + OffsetAt), Head + Entry);
        return alone;
    }

    private static int Decoded(byte[] file, nint* image)
    {
        byte[] data = LastOfIcon(file);
        if (GifFrames.Of(data) is { } frames)
        {
            return Made(frames.Count > 1 ? GpImage.Of(frames) : new GpImage(frames.Alone()) { File = FileFormat.Gif, Properties = frames.Properties }, image);
        }
        using SKCodec? codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
        {
            return InvalidParameter;
        }
        (float across, float down) = Resolution.Of(data);
        GpImage made;
        if (codec.Info.IsOpaque)
        {
            SKBitmap bitmap = new(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            codec.GetPixels(bitmap.Info, bitmap.GetPixels());
            made = new GpImage(new Surface(bitmap)) { File = FileFormat.Of(codec.EncodedFormat), Format = codec.EncodedFormat == SKEncodedImageFormat.Ico ? PixelFormat.Argb32 : PixelFormat.Rgb24, DpiX = across, DpiY = down };
        }
        else
        {
            // As the file has it: a pixel that shows nothing may have a color all the same.
            PictureRows rows = new(codec.Info.Width, codec.Info.Height, PixelFormat.Argb32);
            codec.GetPixels(new SKImageInfo(rows.Width, rows.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul), (nint)rows.Scan, rows.Stride, SKCodecOptions.Default);
            made = new GpImage(rows) { File = FileFormat.Of(codec.EncodedFormat), DpiX = across, DpiY = down };
        }
        return Made(made, image);
    }

    public static int GdipLoadImageFromFile(char* file, nint* image) => Answers.PathAt(new string(file)) is var path && File.Exists(path) ? Decoded(File.ReadAllBytes(path), image) : FileNotFound;
    public static int GdipLoadImageFromFileICM(char* file, nint* image) => GdipLoadImageFromFile(file, image);
    public static int GdipCreateBitmapFromFile(char* file, nint* image) => GdipLoadImageFromFile(file, image);
    public static int GdipCreateBitmapFromFileICM(char* file, nint* image) => GdipLoadImageFromFile(file, image);
    public static int GdipLoadImageFromStream(nint stream, nint* image) => Decoded(ComStream.Read(stream), image);
    public static int GdipLoadImageFromStreamICM(nint stream, nint* image) => GdipLoadImageFromStream(stream, image);
    public static int GdipCreateBitmapFromStream(nint stream, nint* image) => GdipLoadImageFromStream(stream, image);
    public static int GdipCreateBitmapFromStreamICM(nint stream, nint* image) => GdipLoadImageFromStream(stream, image);
    public static int GdipCreateBitmapFromHICON(nint icon, nint* image) => Handles.Of<GdiIcon>(icon) is { } held ? Made(new GpImage(new Surface(held.Picture.Copy())), image) : InvalidParameter;

    /// <summary>An icon made of a picture is told its colors thinned by how solid they are, as on Windows, though what is drawn of it isn't dark for that here.</summary>
    public static int GdipCreateHICONFromBitmap(nint image, nint* icon)
    {
        SKBitmap picture = I(image).Surface.Plain.Copy();
        uint[] thinned = new ReadOnlySpan<uint>((void*)picture.GetPixels(), picture.RowBytes / sizeof(uint) * picture.Height).ToArray();
        return Give(icon, Handles.Add(new GdiIcon(picture, colors: picture.RowBytes == picture.Width * sizeof(uint) ? thinned : null)));
    }

    public static int GdipCloneImage(nint image, nint* to) => Made(I(image).Clone(), to);
    public static int GdipDisposeImage(nint image) => Free(image);

    /// <summary>A metafile that records what is drawn on it, for a printer's page: its preview is made of these. One of a screen's is not made here.</summary>
    public static int GdipRecordMetafile(nint context, int type, RectF* frame, int unit, char* description, nint* metafile)
    {
        const int Pixel = 2, Hundredths = 7;
        if (DeviceContext.Of(context)?.Printing is not { } page || frame == null)
        {
            *metafile = 0;
            return GenericError;
        }
        // Hundredths of a millimeter where it says so (GdiCompatible), else a unit of measure.
        float dots = unit == Hundredths ? PrintMode.Dots / 2540f : unit == Pixel ? 1 : GpGraphics.UnitPixels(unit, PrintMode.Dots);
        return Made(GpImage.Recording(page, Math.Max(1, (int)MathF.Round(frame->Width * dots)), Math.Max(1, (int)MathF.Round(frame->Height * dots))), metafile);
    }
    public static int GdipImageForceValidation(nint image) => Set(I(image));

    private static int Part(nint image, SKRectI part, int format, nint* to)
    {
        const int OfPicture = 0;
        GpImage of = I(image);
        format = format == OfPicture ? of.Format : format;
        if (!PixelFormat.IsRead(format))
        {
            return OutOfMemory;
        }
        if (part.Left < 0 || part.Top < 0 || part.Width <= 0 || part.Height <= 0 || part.Right > of.Width || part.Bottom > of.Height)
        {
            return OutOfMemory;
        }
        if (of.HasRows || format != of.Format)
        {
            PictureRows cut = new(part.Width, part.Height, format) { Palette = format == of.Format ? [.. of.Rows.Palette] : Palettes.Of(format, isMade: true), IsMade = true };
            PictureRows.Copy(of.Rows, part.Left, part.Top, cut, 0, 0, part.Width, part.Height);
            return Made(new GpImage(cut) { DpiX = of.DpiX, DpiY = of.DpiY }, to);
        }
        Surface drawn = Surface.Of(part.Width, part.Height, 1, PixelFormat.IsOpaque(format));
        drawn.Bitmap.Erase(drawn.IsOpaque ? SKColors.Black : SKColors.Transparent);
        drawn.Lay(of.Surface.Plain, -part.Left, -part.Top);
        return Made(new GpImage(drawn) { Format = format, DpiX = of.DpiX, DpiY = of.DpiY }, to);
    }

    public static int GdipCloneBitmapAreaI(int x, int y, int w, int h, int format, nint image, nint* to) => Part(image, SKRectI.Create(x, y, w, h), format, to);
    public static int GdipCloneBitmapArea(float x, float y, float w, float h, int format, nint image, nint* to) => Part(image, SKRectI.Round(SKRect.Create(x, y, w, h)), format, to);

    /// <summary>A picture turned by quarters (the kind's low two bits), then mirrored across where its third is set.</summary>
    public static int GdipImageRotateFlip(nint image, int kind)
    {
        const int Quarters = 3, Mirrored = 4;
        I(image).Turn(kind & Quarters, (kind & Mirrored) != 0);
        return Ok;
    }

    /// <summary>A picture drawn small, at a size where the program asks one.</summary>
    public static int GdipGetImageThumbnail(nint image, uint w, uint h, nint* small, nint callback, void* data)
    {
        const uint Side = 120;
        (w, h) = w == 0 || h == 0 ? (Side, Side) : (w, h);
        Surface made = Surface.Of((int)w, (int)h, 1, opaque: false);
        using SKImage whole = SKImage.FromBitmap(I(image).Pixels);
        made.Canvas.DrawImage(whole, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell), null);
        return Made(new GpImage(made) { Format = PixelFormat.PremultipliedArgb32 }, small);
    }

    /// <summary>A bitmap: no picture of drawing calls is read.</summary>
    public static int GdipGetImageType(nint image, int* type) => Give(type, I(image) is not { } held ? 0 : held.IsDrawn ? 2 : 1);

    public static int GdipGetImageWidth(nint image, uint* w) => Give(w, (uint)I(image).Width);
    public static int GdipGetImageHeight(nint image, uint* h) => Give(h, (uint)I(image).Height);

    public static int GdipGetImageDimension(nint image, float* w, float* h)
    {
        (*w, *h) = (I(image).Width, I(image).Height);
        return Ok;
    }

    public static int GdipGetImageHorizontalResolution(nint image, float* dpi) => Give(dpi, I(image).DpiX);
    public static int GdipGetImageVerticalResolution(nint image, float* dpi) => Give(dpi, I(image).DpiY);

    public static int GdipBitmapSetResolution(nint image, float x, float y)
    {
        (I(image).DpiX, I(image).DpiY) = (x, y);
        return Ok;
    }

    public static int GdipGetImagePixelFormat(nint image, int* format) => Give(format, I(image).Format);
    public static int GdipGetImageRawFormat(nint image, Guid* format) => Give(format, I(image).File);

    /// <summary>ImageFlags: whether it has an alpha, its colors' kind, and that its resolution and its pixels' size are real.</summary>
    public static int GdipGetImageFlags(nint image, uint* flags)
    {
        const uint HasAlpha = 0x2, IsRgb = 0x10, RealDpi = 0x1000, RealPixels = 0x2000, ReadOnly = 0x10000, OfGdi = 0x40000;
        GpImage held = I(image);
        if (held.IsOfGdi)
        {
            return Give(flags, (PixelFormat.IsIndexed(held.Format) ? HasAlpha : 0) | IsRgb | RealPixels | ReadOnly | OfGdi);
        }
        return Give(flags, held.File == FileFormat.Memory ? (PixelFormat.IsOpaque(held.Format) ? 0 : HasAlpha) : (IsSeenThrough(held) ? HasAlpha : 0) | IsRgb | RealDpi | RealPixels | ReadOnly);
    }

    /// <summary>Whether pixels may be unseen: a moving one's where its first frame has such a color, one of numbered colors where one of those is.</summary>
    private static bool IsSeenThrough(GpImage image) => image.Moving?.HasUnseen ?? (PixelFormat.IsIndexed(image.Format) ? PaletteOf(image).Any(each => each < 0xFF000000) : !PixelFormat.IsOpaque(image.Format));

    public static int GdipGetImageBounds(nint image, RectF* area, int* unit)
    {
        const int Pixel = 2;
        *area = new RectF(0, 0, I(image).Width, I(image).Height);
        return Give(unit, Pixel);
    }

    /// <summary>What its frames are of: a GIF's of time, moving or not, any other picture's one is a page.</summary>
    private static Guid DimensionOf(GpImage image) => image.File == FileFormat.Gif ? new("6aedbd6d-3fb5-418a-83a6-7f45229dc872") : new("7462dc86-6180-4c7e-8e3f-ee7333a7a483");

    public static int GdipImageGetFrameDimensionsCount(nint image, uint* n) => Give(n, 1u);

    public static int GdipImageGetFrameDimensionsList(nint image, Guid* kinds, uint n) => n == 0 ? InvalidParameter : Give(kinds, DimensionOf(I(image)));

    /// <summary>How many of a dimension: a file's picture has those of its own alone, and one made by a program has one of each.</summary>
    public static int GdipImageGetFrameCount(nint image, Guid* kind, uint* n) =>
        I(image).File == FileFormat.Memory || *kind == DimensionOf(I(image)) ? Give(n, (uint)(I(image).Moving?.Count ?? 1)) : GenericError;

    public static int GdipImageSelectActiveFrame(nint image, Guid* kind, uint at)
    {
        GpImage held = I(image);
        if (held.Locked is not null)
        {
            return WrongState;
        }
        if (held.Moving is not { } frames || *kind != DimensionOf(held))
        {
            // The first of any is the one there is, and a program's own picture takes whatever it is asked.
            return at == 0 || held.File == FileFormat.Memory ? Ok : GenericError;
        }
        if (at >= frames.Count)
        {
            return GenericError;
        }
        held.Show((int)at);
        return Ok;
    }

    public static int GdipBitmapGetPixel(nint image, int x, int y, uint* argb)
    {
        GpImage held = I(image);
        if (held.Locked is not null)
        {
            return WrongState;
        }
        if (x < 0 || y < 0 || x >= held.Width || y >= held.Height || !PixelFormat.IsRead(held.Format))
        {
            return InvalidParameter;
        }
        return Give(argb, held.At(x, y));
    }

    public static int GdipBitmapSetPixel(nint image, int x, int y, uint argb)
    {
        GpImage held = I(image);
        if (held.Locked is not null)
        {
            return WrongState;
        }
        if (x < 0 || y < 0 || x >= held.Width || y >= held.Height || !PixelFormat.IsRead(held.Format))
        {
            return InvalidParameter;
        }
        held.Set(x, y, argb);
        return Ok;
    }

    /// <summary>The colors an indexed picture's pixels name (ColorPalette): its flags, how many, and each.</summary>
    public static int GdipGetImagePaletteSize(nint image, int* size) => Give(size, PaletteHead + (Math.Max(1, PaletteOf(I(image)).Length) * sizeof(uint)));

    private const int PaletteHead = 2 * sizeof(uint);

    private static uint[] PaletteOf(GpImage image) => PixelFormat.IsIndexed(image.Format) ? image.Rows.Palette : [];

    public static int GdipGetImagePalette(nint image, uint* into, int size)
    {
        uint[] colors = PaletteOf(I(image));
        if (size < PaletteHead + (colors.Length * sizeof(uint)))
        {
            return InvalidParameter;
        }
        (into[0], into[1]) = (colors.Length == 0 ? 0 : (uint)(I(image).Rows.Flags ?? Palettes.FlagsOf(I(image).Format, I(image).Rows.IsMade)), (uint)colors.Length);
        colors.CopyTo(new Span<uint>(into + 2, colors.Length));
        return Ok;
    }

    public static int GdipSetImagePalette(nint image, uint* from)
    {
        GpImage held = I(image);
        if (!PixelFormat.IsIndexed(held.Format) || from[1] > 256)
        {
            return InvalidParameter;
        }
        (held.Rows.Palette, held.Rows.Flags) = (new ReadOnlySpan<uint>(from + 2, (int)from[1]).ToArray(), (int)from[0]);
        held.Written();
        return Ok;
    }

    /// <summary>BitmapData.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bits
    {
        public uint Width, Height;
        public int Stride, Format;
        public nint Scan, Reserved;
    }

    /// <summary>A part's pixels for a program in a format it names: where the picture has them, if it is the picture's own, or in memory made for that or given by the program.</summary>
    public static int GdipBitmapLockBits(nint image, RectI* area, uint flags, int format, Bits* data)
    {
        const uint Reads = 1, Writes = 2, OwnMemory = 4;
        GpImage held = I(image);
        bool isWhole = area == null || (area->X, area->Y, area->Width, area->Height) == (0, 0, 0, 0);
        SKRectI part = isWhole ? new SKRectI(0, 0, held.Width, held.Height) : SKRectI.Create(area->X, area->Y, area->Width, area->Height);
        if (held.Locked is not null)
        {
            return WrongState;
        }
        if (part.Left < 0 || part.Top < 0 || part.Width <= 0 || part.Height <= 0 || part.Right > held.Width || part.Bottom > held.Height || !PixelFormat.IsRead(format) || !PixelFormat.IsRead(held.Format))
        {
            return InvalidParameter;
        }
        if ((flags & Reads) != 0 && PixelFormat.IsIndexed(format) && PixelFormat.IsIndexed(held.Format) && PixelFormat.BitsOf(format) < PixelFormat.BitsOf(held.Format))
        {
            return InvalidParameter;
        }
        bool isGiven = (flags & OwnMemory) != 0;
        PictureRows from = held.Rows;
        PictureRows? given = null;
        if (isGiven)
        {
            given = new PictureRows(part.Width, part.Height, format, data->Stride, (byte*)data->Scan);
        }
        else if (format != held.Format || PixelFormat.BitsOf(format) < 8)
        {
            given = new PictureRows(part.Width, part.Height, format);
        }
        if (given is not null && ((flags & Reads) != 0 || !isGiven))
        {
            PictureRows.Copy(from, part.Left, part.Top, given, 0, 0, part.Width, part.Height);
        }
        *data = new Bits
        {
            Width = (uint)part.Width, Height = (uint)part.Height, Format = format, Stride = given?.Stride ?? from.Stride,
            Scan = given is not null ? (nint)given.Scan : (nint)(from.Row(part.Top) + ((nint)part.Left * PixelFormat.BitsOf(format) / 8)),
        };
        held.Locked = (part, (flags & Writes) != 0, given);
        return Ok;
    }

    public static int GdipBitmapUnlockBits(nint image, Bits* data)
    {
        GpImage held = I(image);
        if (held.Locked is not var (part, writes, given))
        {
            return GenericError;
        }
        held.Locked = null;
        if (writes)
        {
            if (given is not null)
            {
                PictureRows.Copy(given, 0, 0, held.Rows, part.Left, part.Top, part.Width, part.Height);
            }
            held.Written();
        }
        given?.Free();
        return Ok;
    }
}
