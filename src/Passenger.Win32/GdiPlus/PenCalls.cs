using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s pens.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class PenCalls
{
    private static GpPen Pen(nint pen) => Of<GpPen>(pen);

    public static int GdipCreatePen1(uint argb, float width, int unit, nint* pen) => Made(new GpPen { Brush = new GpSolid(argb), Width = width }, pen);
    public static int GdipCreatePen2(nint brush, float width, int unit, nint* pen) => Made(new GpPen { Brush = Of<GpBrush>(brush).Clone(), Width = width }, pen);
    public static int GdipClonePen(nint pen, nint* to) => Made(Pen(pen).Clone(), to);
    public static int GdipDeletePen(nint pen) => Free(pen);
    public static int GdipGetPenWidth(nint pen, float* w) => Give(w, Pen(pen).Width);
    public static int GdipSetPenWidth(nint pen, float w) => Set(Pen(pen).Width = w);
    public static int GdipGetPenColor(nint pen, uint* argb) => Give(argb, Pen(pen).Brush is GpSolid s ? s.Argb : 0);

    public static int GdipSetPenColor(nint pen, uint argb)
    {
        Pen(pen).Take(new GpSolid(argb));
        return Ok;
    }

    public static int GdipGetPenBrushFill(nint pen, nint* b) => Made(Pen(pen).Brush.Clone(), b);

    public static int GdipSetPenBrushFill(nint pen, nint b)
    {
        Pen(pen).Take(Of<GpBrush>(b).Clone());
        return Ok;
    }

    public static int GdipGetPenFillType(nint pen, int* t) => Give(t, Pen(pen).Brush.Kind);
    public static int GdipGetPenDashStyle(nint pen, int* s) => Give(s, Pen(pen).DashStyle);
    public static int GdipSetPenDashStyle(nint pen, int s) => Set(Pen(pen).DashStyle = s);
    public static int GdipGetPenDashCount(nint pen, int* n) => Give(n, Pen(pen).DashLengths.Length);

    public static int GdipSetPenDashArray(nint pen, float* lengths, int n)
    {
        (Pen(pen).Dashes, Pen(pen).DashStyle) = (Numbers(lengths, n), GpPen.OwnDashes);
        return Ok;
    }

    public static int GdipGetPenDashArray(nint pen, float* lengths, int n)
    {
        Pen(pen).DashLengths.AsSpan(0, n).CopyTo(new Span<float>(lengths, n));
        return Ok;
    }

    public static int GdipGetPenDashOffset(nint pen, float* o) => Give(o, Pen(pen).DashOffset);
    public static int GdipSetPenDashOffset(nint pen, float o) => Set(Pen(pen).DashOffset = o);
    public static int GdipGetPenStartCap(nint pen, int* c) => Give(c, Pen(pen).StartCap);
    public static int GdipSetPenStartCap(nint pen, int c) => Set(Pen(pen).StartCap = c);
    public static int GdipGetPenEndCap(nint pen, int* c) => Give(c, Pen(pen).EndCap);
    public static int GdipSetPenEndCap(nint pen, int c) => Set(Pen(pen).EndCap = c);
    public static int GdipGetPenDashCap197819(nint pen, int* c) => Give(c, Pen(pen).DashCap);
    public static int GdipSetPenDashCap197819(nint pen, int c) => Set(Pen(pen).DashCap = c);

    public static int GdipSetPenLineCap197819(nint pen, int s, int e, int d)
    {
        GpPen held = Pen(pen);
        (held.StartCap, held.EndCap, held.DashCap) = (s, e, d);
        return Ok;
    }

    public static int GdipGetPenLineJoin(nint pen, int* j) => Give(j, Pen(pen).Join);
    public static int GdipSetPenLineJoin(nint pen, int j) => Set(Pen(pen).Join = j);
    public static int GdipGetPenMiterLimit(nint pen, float* m) => Give(m, Pen(pen).Miter);
    public static int GdipSetPenMiterLimit(nint pen, float m) => Set(Pen(pen).Miter = m);
    public static int GdipGetPenMode(nint pen, int* m) => Give(m, Pen(pen).Alignment);
    public static int GdipSetPenMode(nint pen, int m) => Set(Pen(pen).Alignment = m);
    public static int GdipGetPenCompoundCount(nint pen, int* n) => Give(n, Pen(pen).Compound.Length);

    public static int GdipSetPenCompoundArray(nint pen, float* places, int n) => Set(Pen(pen).Compound = Numbers(places, n));

    public static int GdipGetPenCompoundArray(nint pen, float* places, int n)
    {
        Pen(pen).Compound.AsSpan(0, n).CopyTo(new Span<float>(places, n));
        return Ok;
    }

    public static int GdipGetPenTransform(nint pen, nint m) => Set(Of<GpMatrix>(m).M = Pen(pen).Matrix);
    public static int GdipSetPenTransform(nint pen, nint m) => Set(Pen(pen).Matrix = GpMatrix.Of(m));
    public static int GdipResetPenTransform(nint pen) => Set(Pen(pen).Matrix = SKMatrix.Identity);
    public static int GdipMultiplyPenTransform(nint pen, nint m, int order) => Turn(pen, GpMatrix.Of(m), order);
    public static int GdipTranslatePenTransform(nint pen, float x, float y, int order) => Turn(pen, SKMatrix.CreateTranslation(x, y), order);
    public static int GdipScalePenTransform(nint pen, float x, float y, int order) => Turn(pen, SKMatrix.CreateScale(x, y), order);
    public static int GdipRotatePenTransform(nint pen, float angle, int order) => Turn(pen, SKMatrix.CreateRotationDegrees(angle), order);

    private static int Turn(nint pen, SKMatrix by, int order) => Set(Pen(pen).Matrix = GpMatrix.Joined(Pen(pen).Matrix, by, order));
}
