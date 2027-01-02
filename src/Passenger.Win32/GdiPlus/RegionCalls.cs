using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s regions.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class RegionCalls
{
    private static SKMatrix MatrixOf(nint graphics) => Handles.Of<GpGraphics>(graphics)?.Matrix ?? SKMatrix.Identity;

    private static int Combined(nint r, int mode, object? what)
    {
        R(r).Combine(mode, what);
        return Ok;
    }

    private static int Moved(nint r, SKMatrix by)
    {
        R(r).Transform(by);
        return Ok;
    }

    public static int GdipCreateRegion(nint* r) => Made(GpRegion.Of(null), r);
    public static int GdipCreateRegionRect(RectF* rect, nint* r) => Made(GpRegion.Of((SKRect)(*rect)), r);
    public static int GdipCreateRegionPath(nint p, nint* r) => Made(GpRegion.Of(P(p).Clone()), r);
    public static int GdipCreateRegionHrgn(nint h, nint* r) => Made(GpRegion.Of(new SKRegion(Of<GdiRegion>(h).Region)), r);
    public static int GdipCloneRegion(nint r, nint* to) => Made(R(r).Clone(), to);
    public static int GdipDeleteRegion(nint r) => Free(r);

    public static int GdipSetInfinite(nint r) => Combined(r, GpRegion.Replace, null);
    public static int GdipSetEmpty(nint r) => Combined(r, GpRegion.Replace, SKRect.Empty);
    public static int GdipCombineRegionRect(nint r, RectF* area, int mode) => Combined(r, mode, (SKRect)(*area));
    public static int GdipCombineRegionRectI(nint r, RectI* area, int mode) => Combined(r, mode, (SKRect)(*area));
    public static int GdipCombineRegionPath(nint r, nint p, int mode) => Combined(r, mode, P(p).Clone());
    public static int GdipCombineRegionRegion(nint r, nint other, int mode) => Combined(r, mode, R(other).Clone());
    public static int GdipTranslateRegion(nint r, float x, float y) => Moved(r, SKMatrix.CreateTranslation(x, y));
    public static int GdipTransformRegion(nint r, nint m) => Moved(r, GpMatrix.Of(m));
    public static int GdipIsInfiniteRegion(nint r, nint g, int* b) => Give(b, R(r).Pixels(MatrixOf(g)) is null ? 1 : 0);
    public static int GdipIsEmptyRegion(nint r, nint g, int* b) => Give(b, R(r).Pixels(MatrixOf(g)) is { IsEmpty: true } ? 1 : 0);
    public static int GdipGetRegionBounds(nint r, nint g, RectF* into) => 
        Give(into, R(r).Alone is { } area ? area : R(r).Pixels(MatrixOf(g)) is { } pixels ? MatrixOf(g).Invert().MapRect(pixels.Bounds) : GpRegion.Endless);
    public static int GdipGetRegionHRgn(nint r, nint g, nint* h) => Give(h, R(r).Pixels(MatrixOf(g)) is { } p ? Handles.Add(new GdiRegion(p)) : 0);
    public static int GdipIsVisibleRegionPoint(nint r, float x, float y, nint g, int* b) => Give(b, GpRegion.Pixel(MatrixOf(g).MapPoint(x, y)) is var at && R(r).Pixels(MatrixOf(g))?.Contains(at.X, at.Y) != false ? 1 : 0);
    public static int GdipIsVisibleRegionRect(nint r, float x, float y, float w, float h, nint g, int* b) => Give(b, R(r).Pixels(MatrixOf(g))?.Intersects(GpRegion.Pixels(MatrixOf(g).MapRect(SKRect.Create(x, y, w, h)))) != false ? 1 : 0);

    private static List<SKRectI> Scans(nint r, nint m)
    {
        List<SKRectI> scans = [];
        if (R(r).Pixels(GpMatrix.Of(m)) is not { } pixels)
        {
            return [SKRectI.Round(GpRegion.Endless)];
        }
        using SKRegion.RectIterator each = pixels.CreateRectIterator();
        while (each.Next(out SKRectI scan))
        {
            scans.Add(scan);
        }
        return scans;
    }

    /// <summary>Whether two take the same pixels on a Graphics.</summary>
    public static int GdipIsEqualRegion(nint r, nint other, nint g, int* equal)
    {
        (SKRegion? one, SKRegion? two) = (R(r).Pixels(MatrixOf(g)), R(other).Pixels(MatrixOf(g)));
        return Give(equal, one is null || two is null ? one is null && two is null ? 1 : 0 : GpRegion.Combined(one, two, GpRegion.Xor)!.IsEmpty ? 1 : 0);
    }

    public static int GdipGetRegionScansCount(nint r, uint* n, nint m) => Give(n, (uint)Scans(r, m).Count);

    public static int GdipGetRegionScans(nint r, RectF* into, int* n, nint m)
    {
        List<SKRectI> all = Scans(r, m);
        *n = all.Count;
        for (int i = 0; i < all.Count && into != null; i++)
        {
            into[i] = all[i];
        }
        return Ok;
    }
}
