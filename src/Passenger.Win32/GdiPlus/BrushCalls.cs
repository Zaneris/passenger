using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s brushes: one color, a hatch, a gradient along a line or from a path's middle, a picture.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class BrushCalls
{
    private static GpLine L(nint brush) => Of<GpLine>(brush);

    private static GpTexture T(nint brush) => Of<GpTexture>(brush);

    private static GpPathGradient From(nint brush) => Of<GpPathGradient>(brush);

    /// <summary>A brush moved, turned or scaled, before what was done to it already (0) or after it (1).</summary>
    private static int Turn(GpPlacedBrush brush, SKMatrix by, int order) => Set(brush.Matrix = GpMatrix.Joined(brush.Matrix, by, order));

    public static int GdipCreateSolidFill(uint argb, nint* b) => Made(new GpSolid(argb), b);
    public static int GdipGetSolidFillColor(nint b, uint* argb) => Give(argb, Of<GpSolid>(b).Argb);
    public static int GdipSetSolidFillColor(nint b, uint argb) => Set(Of<GpSolid>(b).Argb = argb);
    public static int GdipCloneBrush(nint b, nint* to) => Made(Of<GpBrush>(b).Clone(), to);
    public static int GdipDeleteBrush(nint b) => Free(b);
    public static int GdipGetBrushType(nint b, int* type) => Give(type, Of<GpBrush>(b).Kind);
    public static int GdipCreateHatchBrush(int style, uint fore, uint back, nint* b) => Made(new GpHatch(style, fore, back), b);
    public static int GdipGetHatchStyle(nint b, int* style) => Give(style, Of<GpHatch>(b).Style);
    public static int GdipGetHatchForegroundColor(nint b, uint* argb) => Give(argb, Of<GpHatch>(b).Fore);
    public static int GdipGetHatchBackgroundColor(nint b, uint* argb) => Give(argb, Of<GpHatch>(b).Back);

    public static int GdipCreateLineBrush(PointF* from, PointF* to, uint first, uint last, int wrap, nint* b)
    {
        RectF area = new(Math.Min(from->X, to->X), Math.Min(from->Y, to->Y), Math.Abs(from->X - to->X), Math.Abs(from->Y - to->Y));
        // A line straight across or down has a square about it.
        const float Whole = 180;
        area = area.Width == 0 ? new RectF(area.X - (area.Height / 2), area.Y, area.Height, area.Height) : area.Height == 0 ? new RectF(area.X, area.Y - (area.Width / 2), area.Width, area.Width) : area;
        GpLine made = GpLine.Across(area, MathF.Atan2(to->Y - from->Y, to->X - from->X) * Whole / MathF.PI);
        (made.First, made.Last, made.WrapMode) = (first, last, wrap);
        return Made(made, b);
    }

    public static int GdipCreateLineBrushFromRect(RectF* area, uint first, uint last, int mode, int wrap, nint* b)
    {
        const int Down = 1, Forward = 2, Backward = 3, Straight = 90, Turned = 180;
        // Along one diagonal, its colors' lines along the other.
        float diagonal = MathF.Atan2(area->Width, area->Height) * Turned / MathF.PI;
        float angle = mode switch { Down => Straight, Forward => diagonal, Backward => Turned - diagonal, _ => 0 };
        return GdipCreateLineBrushFromRectWithAngle(area, first, last, angle, 0, wrap, b);
    }

    /// <summary>A gradient at an angle, taken in the rectangle's own proportions where it is to scale with it.</summary>
    public static int GdipCreateLineBrushFromRectWithAngle(RectF* area, uint first, uint last, float angle, int scales, int wrap, nint* b)
    {
        if (area->Width == 0 || area->Height == 0)
        {
            return InvalidParameter;
        }
        GpLine made = GpLine.Across(*area, angle, scales != 0);
        (made.First, made.Last, made.WrapMode) = (first, last, wrap);
        return Made(made, b);
    }

    public static int GdipGetLineColors(nint b, uint* colors)
    {
        (colors[0], colors[1]) = (L(b).First, L(b).Last);
        return Ok;
    }

    public static int GdipSetLineColors(nint b, uint first, uint last)
    {
        (L(b).First, L(b).Last) = (first, last);
        return Ok;
    }

    public static int GdipGetLineRect(nint b, RectF* area) => Give(area, L(b).Area);
    public static int GdipGetLineWrapMode(nint b, int* wrap) => Give(wrap, L(b).WrapMode);
    public static int GdipSetLineWrapMode(nint b, int wrap) => Set(L(b).WrapMode = wrap);
    public static int GdipGetLineGammaCorrection(nint b, int* on) => Give(on, L(b).Gamma ? 1 : 0);
    public static int GdipSetLineGammaCorrection(nint b, int on) => Set(L(b).Gamma = on != 0);

    public static int GdipGetLineBlendCount(nint b, int* n) => Give(n, Mixed(L(b).Blend).Shares.Length);
    public static int GdipGetLineBlend(nint b, float* shares, float* places, int n) => Written(Mixed(L(b).Blend), shares, places, n);
    public static int GdipSetLineBlend(nint b, float* shares, float* places, int n) => Set(L(b).Blend = new GpBlend { Mixed = (Numbers(shares, n), Numbers(places, n)) });
    public static int GdipGetLinePresetBlendCount(nint b, int* n) => Give(n, L(b).Blend.Passed?.Colors.Length ?? 0);
    public static int GdipGetLinePresetBlend(nint b, uint* colors, float* places, int n) => Written(L(b).Blend, colors, places, n);
    public static int GdipSetLinePresetBlend(nint b, uint* colors, float* places, int n) => Set(L(b).Blend = new GpBlend { Passed = (Colors(colors, n), Numbers(places, n)) });
    public static int GdipSetLineSigmaBlend(nint b, float focus, float most) => Set(L(b).Blend = GpBlend.Bell(focus, most));
    public static int GdipSetLineLinearBlend(nint b, float focus, float most) => Set(L(b).Blend = GpBlend.Straight(focus, most));

    private static (float[] Shares, float[] Places) Mixed(GpBlend blend) => blend.Mixed ?? ([1], [0]);

    private static int Written((float[] Shares, float[] Places) blend, float* shares, float* places, int n)
    {
        blend.Shares.AsSpan(0, Math.Min(n, blend.Shares.Length)).CopyTo(new Span<float>(shares, n));
        blend.Places.AsSpan(0, Math.Min(n, blend.Places.Length)).CopyTo(new Span<float>(places, n));
        return Ok;
    }

    private static int Written(GpBlend blend, uint* colors, float* places, int n)
    {
        if (blend.Passed is not { } passed)
        {
            return InvalidParameter;
        }
        passed.Colors.AsSpan(0, Math.Min(n, passed.Colors.Length)).CopyTo(new Span<uint>(colors, n));
        passed.Places.AsSpan(0, Math.Min(n, passed.Places.Length)).CopyTo(new Span<float>(places, n));
        return Ok;
    }

    public static int GdipGetLineTransform(nint b, nint m) => Set(Of<GpMatrix>(m).M = L(b).Matrix);
    public static int GdipSetLineTransform(nint b, nint m) => Set(L(b).Matrix = GpMatrix.Of(m));
    public static int GdipResetLineTransform(nint b) => Set(L(b).Matrix = SKMatrix.Identity);
    public static int GdipMultiplyLineTransform(nint b, nint m, int order) => Turn(L(b), GpMatrix.Of(m), order);
    public static int GdipTranslateLineTransform(nint b, float x, float y, int order) => Turn(L(b), SKMatrix.CreateTranslation(x, y), order);
    public static int GdipScaleLineTransform(nint b, float x, float y, int order) => Turn(L(b), SKMatrix.CreateScale(x, y), order);
    public static int GdipRotateLineTransform(nint b, float angle, int order) => Turn(L(b), SKMatrix.CreateRotationDegrees(angle), order);

    public static int GdipCreateTexture(nint image, int wrap, nint* b) => Textured(I(image), wrap, new SKRectI(0, 0, I(image).Width, I(image).Height), b);
    public static int GdipCreateTexture2(nint image, int wrap, float x, float y, float w, float h, nint* b) => Textured(I(image), wrap, SKRectI.Round(SKRect.Create(x, y, w, h)), b);

    public static int GdipCreateTextureIA(nint image, nint attributes, float x, float y, float w, float h, nint* b) =>
        Textured(I(image), Handles.Of<GpAttributes>(attributes)?.WrapMode ?? Wrap.Tile, SKRectI.Round(SKRect.Create(x, y, w, h)), b);

    private static int Textured(GpImage image, int wrap, SKRectI part, nint* b) => Made(new GpTexture(image.Clone(), part) { WrapMode = wrap }, b);

    public static int GdipGetTextureImage(nint b, nint* image) => Made(T(b).Image.Clone(), image);
    public static int GdipGetTextureWrapMode(nint b, int* wrap) => Give(wrap, T(b).WrapMode);
    public static int GdipSetTextureWrapMode(nint b, int wrap) => Set(T(b).WrapMode = wrap);
    public static int GdipGetTextureTransform(nint b, nint m) => Set(Of<GpMatrix>(m).M = T(b).Matrix);
    public static int GdipSetTextureTransform(nint b, nint m) => Set(T(b).Matrix = GpMatrix.Of(m));
    public static int GdipResetTextureTransform(nint b) => Set(T(b).Matrix = SKMatrix.Identity);
    public static int GdipMultiplyTextureTransform(nint b, nint m, int order) => Turn(T(b), GpMatrix.Of(m), order);
    public static int GdipTranslateTextureTransform(nint b, float x, float y, int order) => Turn(T(b), SKMatrix.CreateTranslation(x, y), order);
    public static int GdipScaleTextureTransform(nint b, float x, float y, int order) => Turn(T(b), SKMatrix.CreateScale(x, y), order);
    public static int GdipRotateTextureTransform(nint b, float angle, int order) => Turn(T(b), SKMatrix.CreateRotationDegrees(angle), order);

    public static int GdipCreatePathGradientFromPath(nint p, nint* b) => Made(new GpPathGradient(P(p).Clone()), b);
    public static int GdipCreatePathGradient(PointF* points, int n, int wrap, nint* b) => Around(Points(points, n), wrap, b);
    public static int GdipCreatePathGradientI(Point* points, int n, int wrap, nint* b) => Around(Points(points, n), wrap, b);

    private static int Around(SKPoint[] points, int wrap, nint* b)
    {
        GpPath path = new();
        path.Polygon(points);
        return Made(new GpPathGradient(path) { WrapMode = wrap }, b);
    }

    public static int GdipGetPathGradientCenterColor(nint b, uint* argb) => Give(argb, From(b).Center);
    public static int GdipSetPathGradientCenterColor(nint b, uint argb) => Set(From(b).Center = argb);
    public static int GdipGetPathGradientCenterPoint(nint b, PointF* point) => Give(point, From(b).Middle);
    public static int GdipSetPathGradientCenterPoint(nint b, PointF* point) => Set(From(b).Middle = *point);
    public static int GdipGetPathGradientPointCount(nint b, int* n) => Give(n, From(b).Path.Points.Count);
    public static int GdipGetPathGradientSurroundColorCount(nint b, int* n) => Give(n, From(b).Path.Points.Count);
    public static int GdipSetPathGradientSurroundColorsWithCount(nint b, uint* colors, int* n) => Set(From(b).Around = Colors(colors, *n));

    /// <summary>The colors round the path, one a point, the last given going on to its end.</summary>
    public static int GdipGetPathGradientSurroundColorsWithCount(nint b, uint* colors, int* n)
    {
        uint[] around = From(b).Around;
        for (int i = 0; i < *n; i++)
        {
            colors[i] = around[Math.Min(i, around.Length - 1)];
        }
        return Give(n, around.Length);
    }

    public static int GdipGetPathGradientRect(nint b, RectF* area) => Give(area, From(b).Area);
    public static int GdipGetPathGradientWrapMode(nint b, int* wrap) => Give(wrap, From(b).WrapMode);
    public static int GdipSetPathGradientWrapMode(nint b, int wrap) => Set(From(b).WrapMode = wrap);

    public static int GdipGetPathGradientFocusScales(nint b, float* x, float* y)
    {
        (*x, *y) = (From(b).Focus.X, From(b).Focus.Y);
        return Ok;
    }

    public static int GdipSetPathGradientFocusScales(nint b, float x, float y) => Set(From(b).Focus = new PointF(x, y));
    public static int GdipGetPathGradientBlendCount(nint b, int* n) => Give(n, Mixed(From(b).Blend).Shares.Length);
    public static int GdipGetPathGradientBlend(nint b, float* shares, float* places, int n) => Written(Mixed(From(b).Blend), shares, places, n);
    public static int GdipSetPathGradientBlend(nint b, float* shares, float* places, int n) => Set(From(b).Blend = new GpBlend { Mixed = (Numbers(shares, n), Numbers(places, n)) });
    public static int GdipGetPathGradientPresetBlendCount(nint b, int* n) => Give(n, From(b).Blend.Passed?.Colors.Length ?? 0);
    public static int GdipGetPathGradientPresetBlend(nint b, uint* colors, float* places, int n) => Written(From(b).Blend, colors, places, n);
    public static int GdipSetPathGradientPresetBlend(nint b, uint* colors, float* places, int n) => Set(From(b).Blend = new GpBlend { Passed = (Colors(colors, n), Numbers(places, n)) });
    public static int GdipSetPathGradientSigmaBlend(nint b, float focus, float most) => Set(From(b).Blend = GpBlend.Bell(focus, most));
    public static int GdipSetPathGradientLinearBlend(nint b, float focus, float most) => Set(From(b).Blend = GpBlend.Straight(focus, most));
    public static int GdipGetPathGradientTransform(nint b, nint m) => Set(Of<GpMatrix>(m).M = From(b).Matrix);
    public static int GdipSetPathGradientTransform(nint b, nint m) => Set(From(b).Matrix = GpMatrix.Of(m));
    public static int GdipResetPathGradientTransform(nint b) => Set(From(b).Matrix = SKMatrix.Identity);
    public static int GdipMultiplyPathGradientTransform(nint b, nint m, int order) => Turn(From(b), GpMatrix.Of(m), order);
    public static int GdipTranslatePathGradientTransform(nint b, float x, float y, int order) => Turn(From(b), SKMatrix.CreateTranslation(x, y), order);
    public static int GdipScalePathGradientTransform(nint b, float x, float y, int order) => Turn(From(b), SKMatrix.CreateScale(x, y), order);
    public static int GdipRotatePathGradientTransform(nint b, float angle, int order) => Turn(From(b), SKMatrix.CreateRotationDegrees(angle), order);
}
