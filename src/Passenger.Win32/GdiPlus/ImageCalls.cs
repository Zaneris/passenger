using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s pictures: read, made, cut, turned, and their pixels handed over.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class ImageCalls
{
    public static int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, byte* scan, nint* bitmap)
    {
        bool opaque = PixelFormat.IsOpaque(format);
        // One made of no pixels is to be drawn on, as finely as the windows are.
        Surface surface = Surface.Of(w, h, scan == null ? Screen.Scale : 1, opaque);
        surface.Bitmap.Erase(opaque ? SKColors.Black : SKColors.Transparent);
        GpImage image = new(surface) { Format = format };
        if (scan != null)
        {
            TakeRows(image, new SKRectI(0, 0, w, h), format, scan, stride);
        }
        return Made(image, bitmap);
    }

    public static int GdipCreateBitmapFromGraphics(int w, int h, nint g, nint* bitmap) => Made(new GpImage(Surface.Of(w, h, Screen.Scale, opaque: false)) { Format = PixelFormat.PremultipliedArgb32 }, bitmap);

    public static int GdipCreateBitmapFromHBITMAP(nint handle, nint palette, nint* bitmap)
    {
        return Made(new GpImage(Upright(Of<GdiBitmap>(handle))) { Format = PixelFormat.Rgb32 }, bitmap);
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
        return Give(handle, Handles.Add(new GdiBitmap(surface) { SeenThrough = PixelFormat.IsOpaque(I(image).Format) ? null : SeenThrough(surface.Bitmap, I(image).Surface.Plain) }));
    }

    /// <summary>A picture's colors as they are over a ground, each as solid as the picture is there: what an image list keeps of
    /// one.</summary>
    private static SKBitmap SeenThrough(SKBitmap over, SKBitmap picture)
    {
        SKBitmap seen = GdiIcon.Blank(picture.Width, picture.Height);
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                seen.SetPixel(x, y, over.GetPixel(x, y).WithAlpha(picture.GetPixel(x, y).Alpha));
            }
        }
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
        using SKCodec? codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
        {
            return InvalidParameter;
        }
        SKBitmap bitmap = new(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        codec.GetPixels(bitmap.Info, bitmap.GetPixels());
        (float across, float down) = Resolution.Of(data);
        return Made(new GpImage(new Surface(bitmap)) { File = FileFormat.Of(codec.EncodedFormat), Format = codec.Info.IsOpaque && codec.EncodedFormat != SKEncodedImageFormat.Ico ? PixelFormat.Rgb24 : PixelFormat.Argb32, DpiX = across, DpiY = down }, image);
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
    public static int GdipCreateHICONFromBitmap(nint image, nint* icon) => Give(icon, Handles.Add(new GdiIcon(I(image).Surface.Plain.Copy())));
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
        Surface cut = Surface.Of(part.Width, part.Height, 1, PixelFormat.IsOpaque(format));
        cut.Bitmap.Erase(cut.IsOpaque ? SKColors.Black : SKColors.Transparent);
        cut.Lay(I(image).Surface.Plain, -part.Left, -part.Top);
        return Made(new GpImage(cut) { Format = format, DpiX = I(image).DpiX, DpiY = I(image).DpiY }, to);
    }

    public static int GdipCloneBitmapAreaI(int x, int y, int w, int h, int format, nint image, nint* to) => Part(image, SKRectI.Create(x, y, w, h), format, to);
    public static int GdipCloneBitmapArea(float x, float y, float w, float h, int format, nint image, nint* to) => Part(image, SKRectI.Round(SKRect.Create(x, y, w, h)), format, to);

    /// <summary>A picture turned by quarters (the kind's low two bits), then mirrored across where its third is set.</summary>
    public static int GdipImageRotateFlip(nint image, int kind)
    {
        const int Quarters = 3, Mirrored = 4;
        GpImage held = I(image);
        SKBitmap from = held.Surface.Plain;
        int quarters = kind & Quarters;
        bool upright = quarters % 2 == 0;
        SKBitmap turned = new(new SKImageInfo(upright ? from.Width : from.Height, upright ? from.Height : from.Width, from.ColorType, from.AlphaType));
        for (int y = 0; y < from.Height; y++)
        {
            for (int x = 0; x < from.Width; x++)
            {
                (int across, int down) = quarters switch { 1 => (from.Height - 1 - y, x), 2 => (from.Width - 1 - x, from.Height - 1 - y), 3 => (y, from.Width - 1 - x), _ => (x, y) };
                turned.SetPixel((kind & Mirrored) != 0 ? turned.Width - 1 - across : across, down, from.GetPixel(x, y));
            }
        }
        return Set(held.Surface = new Surface(turned, opaque: held.Surface.IsOpaque));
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
        const uint HasAlpha = 0x2, IsRgb = 0x10, RealDpi = 0x1000, RealPixels = 0x2000, ReadOnly = 0x10000;
        GpImage held = I(image);
        return Give(flags, held.File == FileFormat.Memory ? (PixelFormat.IsOpaque(held.Format) ? 0 : HasAlpha) : (PixelFormat.IsOpaque(held.Format) ? 0 : HasAlpha) | IsRgb | RealDpi | RealPixels | ReadOnly);
    }

    public static int GdipGetImageBounds(nint image, RectF* area, int* unit)
    {
        const int Pixel = 2;
        *area = new RectF(0, 0, I(image).Width, I(image).Height);
        return Give(unit, Pixel);
    }

    /// <summary>A picture has one frame, in time or in pages: a moving one shows its first.</summary>
    public static int GdipImageGetFrameDimensionsCount(nint image, uint* n) => Give(n, 1u);

    public static int GdipImageGetFrameDimensionsList(nint image, Guid* kinds, uint n)
    {
        Guid page = new("7462dc86-6180-4c7e-8e3f-ee7333a7a483");
        return n == 0 ? InvalidParameter : Give(kinds, page);
    }

    public static int GdipImageGetFrameCount(nint image, Guid* kind, uint* n) => Give(n, 1u);
    public static int GdipImageSelectActiveFrame(nint image, Guid* kind, uint at) => at == 0 ? Ok : InvalidParameter;

    /// <summary>What a file says of its picture beside its pixels (a camera, a date): none is read.</summary>
    public static int GdipGetPropertyCount(nint image, uint* n) => Give(n, 0u);

    public static int GdipGetPropertyIdList(nint image, uint n, uint* ids) => Ok;

    public static int GdipGetPropertyItemSize(nint image, uint id, uint* size)
    {
        const int PropertyNotFound = 19;
        *size = 0;
        return PropertyNotFound;
    }

    public static int GdipGetPropertySize(nint image, uint* size, uint* n)
    {
        (*size, *n) = (0, 0);
        return Ok;
    }

    public static int GdipBitmapGetPixel(nint image, int x, int y, uint* argb) =>
        x < 0 || y < 0 || x >= I(image).Width || y >= I(image).Height ? InvalidParameter : Give(argb, (uint)I(image).Surface.Plain.GetPixel(x, y) | (PixelFormat.IsOpaque(I(image).Format) ? 0xFF000000 : 0));

    public static int GdipBitmapSetPixel(nint image, int x, int y, uint argb)
    {
        if (x < 0 || y < 0 || x >= I(image).Width || y >= I(image).Height)
        {
            return InvalidParameter;
        }
        I(image).Surface.Plain.SetPixel(x, y, new SKColor(argb));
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

    /// <summary>A part's pixels copied for a program in a format it names, to memory of its own where it says so.</summary>
    public static int GdipBitmapLockBits(nint image, RectI* area, uint flags, int format, Bits* data)
    {
        const uint Reads = 1, Writes = 2, OwnMemory = 4;
        GpImage held = I(image);
        SKRectI part = area == null ? new SKRectI(0, 0, held.Width, held.Height) : SKRectI.Create(area->X, area->Y, area->Width, area->Height);
        if (held.Locked is not null || part.Left < 0 || part.Top < 0 || part.Right > held.Width || part.Bottom > held.Height)
        {
            const int WrongState = 8;
            return held.Locked is null ? InvalidParameter : WrongState;
        }
        if (PixelFormat.BitsOf(format) is not (24 or 32))
        {
            Failures.Tell($"GdipBitmapLockBits does not answer format {format}");
            return InvalidParameter;
        }
        int stride = Dib.StrideOf(part.Width, PixelFormat.BitsOf(format));
        bool own = (flags & OwnMemory) != 0;
        *data = new Bits { Width = (uint)part.Width, Height = (uint)part.Height, Stride = own ? data->Stride : stride, Format = format, Scan = own ? data->Scan : (nint)NativeMemory.AllocZeroed((nuint)(stride * part.Height)) };
        if ((flags & Reads) != 0 || !own)
        {
            GiveRows(held, part, format, (byte*)data->Scan, data->Stride);
        }
        data->Reserved = own ? 0 : data->Scan;
        held.Locked = (part, (flags & Writes) != 0);
        return Ok;
    }

    public static int GdipBitmapUnlockBits(nint image, Bits* data)
    {
        GpImage held = I(image);
        if (held.Locked is var (part, writes))
        {
            if (writes)
            {
                TakeRows(held, part, data->Format, (byte*)data->Scan, data->Stride);
            }
            held.Locked = null;
        }
        NativeMemory.Free((void*)data->Reserved);
        data->Reserved = 0;
        return Ok;
    }

    private static void GiveRows(GpImage image, SKRectI part, int format, byte* scan, int stride)
    {
        int bytes = PixelFormat.BitsOf(format) / 8;
        for (int y = 0; y < part.Height; y++)
        {
            byte* row = scan + (y * stride);
            for (int x = 0; x < part.Width; x++)
            {
                SKColor color = image.Surface.Plain.GetPixel(part.Left + x, part.Top + y);
                if (format == PixelFormat.PremultipliedArgb32)
                {
                    SKPMColor times = SKPMColor.PreMultiply(color);
                    color = new SKColor(times.Red, times.Green, times.Blue, times.Alpha);
                }
                byte* at = row + (x * bytes);
                (at[0], at[1], at[2]) = (color.Blue, color.Green, color.Red);
                if (bytes == 4)
                {
                    at[3] = color.Alpha;
                }
            }
        }
    }

    /// <summary>A part of a color as it is before its alpha thins it.</summary>
    private static byte Whole(byte thinned, byte alpha) => alpha == 0 ? (byte)0 : (byte)Math.Min(byte.MaxValue, ((thinned * byte.MaxValue) + (alpha / 2)) / alpha);

    private static void TakeRows(GpImage image, SKRectI part, int format, byte* scan, int stride)
    {
        int bytes = PixelFormat.BitsOf(format) / 8;
        if (bytes is not (3 or 4))
        {
            throw new NotSupportedException($"pixels of format {format}");
        }
        for (int y = 0; y < part.Height; y++)
        {
            byte* row = scan + (y * stride);
            for (int x = 0; x < part.Width; x++)
            {
                byte* at = row + (x * bytes);
                SKColor color = new(at[2], at[1], at[0], PixelFormat.IsOpaque(format) ? byte.MaxValue : at[3]);
                if (format == PixelFormat.PremultipliedArgb32)
                {
                    color = new SKColor(Whole(color.Red, color.Alpha), Whole(color.Green, color.Alpha), Whole(color.Blue, color.Alpha), color.Alpha);
                }
                image.Surface.Plain.SetPixel(part.Left + x, part.Top + y, color);
            }
        }
    }
}
