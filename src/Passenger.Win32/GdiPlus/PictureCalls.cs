using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s pictures drawn, and how their colors are changed on the way.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class PictureCalls
{
    /// <summary>How a picture drawn at another size takes its pixels (InterpolationMode).</summary>
    private static SKSamplingOptions SamplingOf(int interpolation)
    {
        const int Bicubic = 4, Nearest = 5, HighBicubic = 7;
        return interpolation switch
        {
            Nearest => new SKSamplingOptions(SKFilterMode.Nearest),
            Bicubic or HighBicubic => new SKSamplingOptions(SKCubicResampler.Mitchell),
            _ => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
        };
    }

    /// <summary>A part of a picture drawn in a place, that place moved, turned or leant by a matrix.</summary>
    private static int Draw(nint g, nint image, SKRect part, SKRect place, nint attributes = 0, SKMatrix? by = null)
    {
        GpGraphics graphics = G(g);
        GpImage held = I(image);
        GpAttributes? changes = Handles.Of<GpAttributes>(attributes);
        if (held.Recorded is { } steps)
        {
            Draw(graphics, steps, part, place, by ?? SKMatrix.Identity);
            return Ok;
        }
        SKBitmap picture = changes?.Changed(held.Surface.Bitmap) ?? held.Surface.Bitmap;
        using SKImage whole = SKImage.FromBitmap(picture);
        using SKPaint paint = new() { ColorFilter = changes?.Filter };
        SKMatrix matrix = graphics.Matrix;
        float fine = held.Surface.Scale;
        bool itself = part.Size == place.Size && by is null && graphics.Matrix.ScaleX == 1 && graphics.Matrix.ScaleY == 1 && graphics.Surface.Scale == fine;
        SKSamplingOptions sampling = itself ? new SKSamplingOptions(SKFilterMode.Nearest) : SamplingOf(graphics.State.Interpolation);
        graphics.Draw(paint, canvas =>
        {
            SKMatrix placed = by ?? SKMatrix.Identity;
            canvas.Concat(in placed);
            if (itself)
            {
                canvas.DrawImage(whole, new SKRect(part.Left * fine, part.Top * fine, part.Right * fine, part.Bottom * fine), place, sampling, paint);
                return;
            }
            // A pixel is taken by its corner: one drawn larger lies half its size before its place, the last fading into nothing.
            (float across, float down) = (place.Width / part.Width, place.Height / part.Height);
            (float beforeX, float beforeY) = graphics.State.PixelOffset is GpState.Half or GpState.HighOffset ? (0, 0) : (Before(across * MathF.Abs(matrix.ScaleX)), Before(down * MathF.Abs(matrix.ScaleY)));
            SKMatrix local = new(across / fine, 0, place.Left - ((part.Left + beforeX) * across), 0, down / fine, place.Top - ((part.Top + beforeY) * down), 0, 0, 1);
            (SKShaderTileMode tileAcross, SKShaderTileMode tileDown) = changes is { WrapMode: not null and var wrap } ? Wrap.Of(wrap.Value) : (SKShaderTileMode.Decal, SKShaderTileMode.Decal);
            paint.Shader = whole.ToShader(tileAcross, tileDown, sampling, local);
            canvas.DrawRect(place, paint);
        }, nudged: false);
        if (picture != held.Surface.Bitmap)
        {
            picture.Dispose();
        }
        return Ok;
    }

    /// <summary>A picture made of drawing steps, which are done again at the size asked, so its letters stay letters.</summary>
    private static void Draw(GpGraphics graphics, Recording steps, SKRect part, SKRect place, SKMatrix by)
    {
        using SKPaint paint = new();
        graphics.DrawAs(paint, canvas =>
        {
            canvas.Concat(in by);
            canvas.ClipRect(place);
            canvas.Translate(place.Left, place.Top);
            canvas.Scale(place.Width / part.Width, place.Height / part.Height);
            canvas.Translate(-part.Left, -part.Top);
            steps.Play(canvas, graphics.Surface.Scale);
        }, nudged: false);
    }

    /// <summary>How far before its place a picture lies, in its own pixels, where each is drawn as so many.</summary>
    private static float Before(float scale) => scale <= 1 ? 0 : (scale - 1) / 2 / scale;

    private static SKRect Whole(nint image) => SKRect.Create(0, 0, I(image).Width, I(image).Height);

    /// <summary>A picture at the size its own resolution gives it.</summary>
    public static int GdipDrawImage(nint g, nint image, float x, float y) =>
        Draw(g, image, Whole(image), SKRect.Create(x, y, I(image).Width * G(g).Dots / G(g).PageUnit / I(image).DpiX, I(image).Height * G(g).Dots / G(g).PageUnit / I(image).DpiY));

    public static int GdipDrawImageI(nint g, nint image, int x, int y) => GdipDrawImage(g, image, x, y);
    public static int GdipDrawImageRect(nint g, nint image, float x, float y, float w, float h) => Draw(g, image, Whole(image), SKRect.Create(x, y, w, h));
    public static int GdipDrawImageRectI(nint g, nint image, int x, int y, int w, int h) => GdipDrawImageRect(g, image, x, y, w, h);

    public static int GdipDrawImagePoints(nint g, nint image, PointF* corners, int n) =>
        Draw(g, image, Whole(image), Whole(image), by: GpMatrix.ToPoints(Whole(image), Points(corners, 3)));

    public static int GdipDrawImagePointsI(nint g, nint image, Point* corners, int n) =>
        Draw(g, image, Whole(image), Whole(image), by: GpMatrix.ToPoints(Whole(image), Points(corners, 3)));

    public static int GdipDrawImagePointRect(nint g, nint image, float x, float y, float fromX, float fromY, float w, float h, int unit) =>
        Draw(g, image, SKRect.Create(fromX, fromY, w, h), SKRect.Create(x, y, w, h));

    public static int GdipDrawImageRectRect(nint g, nint image, float x, float y, float w, float h, float fromX, float fromY, float fromW, float fromH, int unit, nint attributes, nint callback, void* data) =>
        Draw(g, image, SKRect.Create(fromX, fromY, fromW, fromH), SKRect.Create(x, y, w, h), attributes);

    public static int GdipDrawImageRectRectI(nint g, nint image, int x, int y, int w, int h, int fromX, int fromY, int fromW, int fromH, int unit, nint attributes, nint callback, void* data) =>
        GdipDrawImageRectRect(g, image, x, y, w, h, fromX, fromY, fromW, fromH, unit, attributes, callback, data);

    public static int GdipDrawImagePointsRect(nint g, nint image, PointF* corners, int n, float x, float y, float w, float h, int unit, nint attributes, nint callback, void* data)
    {
        SKRect part = SKRect.Create(x, y, w, h);
        return Draw(g, image, part, part, attributes, GpMatrix.ToPoints(part, Points(corners, 3)));
    }

    public static int GdipDrawImagePointsRectI(nint g, nint image, Point* corners, int n, int x, int y, int w, int h, int unit, nint attributes, nint callback, void* data)
    {
        SKRect part = SKRect.Create(x, y, w, h);
        return Draw(g, image, part, part, attributes, GpMatrix.ToPoints(part, Points(corners, 3)));
    }

    public static int GdipCreateImageAttributes(nint* a) => Made(new GpAttributes(), a);

    public static int GdipCloneImageAttributes(nint a, nint* to)
    {
        GpAttributes from = Of<GpAttributes>(a);
        return Made(new GpAttributes { Filter = from.Filter, Key = from.Key, Remapped = new Dictionary<uint, uint>(from.Remapped), WrapMode = from.WrapMode }, to);
    }

    public static int GdipDisposeImageAttributes(nint a) => Free(a);

    public static int GdipSetImageAttributesColorKeys(nint a, int kind, int on, uint low, uint high) => Set(Of<GpAttributes>(a).Key = on != 0 ? (new SKColor(low), new SKColor(high)) : null);

    public static int GdipSetImageAttributesWrapMode(nint a, int wrap, uint argb, int clamp) => Set(Of<GpAttributes>(a).WrapMode = wrap);

    public static int GdipSetImageAttributesRemapTable(nint a, int kind, int on, uint n, uint* pairs)
    {
        Dictionary<uint, uint> remapped = [];
        for (uint i = 0; on != 0 && i < n; i++)
        {
            remapped[pairs[i * 2]] = pairs[(i * 2) + 1];
        }
        return Set(Of<GpAttributes>(a).Remapped = remapped);
    }

    /// <summary>A matrix of five by five, each row what one part of a color gives every part; Skia's rows are what each takes.</summary>
    public static int GdipSetImageAttributesColorMatrix(nint a, int kind, int on, float* matrix, float* gray, int flags)
    {
        const int Parts = 4, From = 5;
        if (on == 0)
        {
            return Set(Of<GpAttributes>(a).Filter = null);
        }
        float[] turned = new float[Parts * From];
        for (int to = 0; to < Parts; to++)
        {
            for (int from = 0; from < From; from++)
            {
                turned[(to * From) + from] = matrix[(from * From) + to];
            }
        }
        return Set(Of<GpAttributes>(a).Filter = SKColorFilter.CreateColorMatrix(turned));
    }
}
