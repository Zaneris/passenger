using System.Runtime.InteropServices;
using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s paths: made, added to, asked of.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class PathCalls
{
    public static int GdipCreatePath(int fill, nint* path) => Made(new GpPath { Fill = fill }, path);

    public static int GdipCreatePath2(PointF* points, byte* types, int count, int fill, nint* path)
    {
        GpPath made = new() { Fill = fill };
        made.Points.AddRange(Points(points, count));
        made.Types.AddRange(new ReadOnlySpan<byte>(types, count));
        return Made(made, path);
    }

    public static int GdipCreatePath2I(Point* points, byte* types, int count, int fill, nint* path)
    {
        GpPath made = new() { Fill = fill };
        made.Points.AddRange(Points(points, count));
        made.Types.AddRange(new ReadOnlySpan<byte>(types, count));
        return Made(made, path);
    }

    public static int GdipClonePath(nint p, nint* to) => Made(P(p).Clone(), to);
    public static int GdipDeletePath(nint p) => Free(p);

    public static int GdipResetPath(nint p)
    {
        GpPath g = P(p);
        g.Points.Clear();
        g.Types.Clear();
        g.Start();
        g.Fill = 0;
        return Ok;
    }

    public static int GdipGetPathFillMode(nint p, int* fill) => Give(fill, P(p).Fill);
    public static int GdipSetPathFillMode(nint p, int fill) => Set(P(p).Fill = fill);

    public static int GdipStartPathFigure(nint p)
    {
        P(p).Start();
        return Ok;
    }

    public static int GdipClosePathFigure(nint p)
    {
        P(p).Close();
        return Ok;
    }

    public static int GdipClosePathFigures(nint p)
    {
        GpPath g = P(p);
        for (int i = 1; i <= g.Types.Count; i++)
        {
            if (i == g.Types.Count || (g.Types[i] & GpPath.KindMask) == GpPath.StartKind)
            {
                g.Types[i - 1] |= GpPath.Closes;
            }
        }
        g.Start();
        return Ok;
    }

    public static int GdipAddPathLine(nint p, float a, float b, float c, float d)
    {
        P(p).Line(new SKPoint(a, b));
        P(p).Line(new SKPoint(c, d));
        return Ok;
    }

    public static int GdipAddPathLine2(nint p, PointF* at, int n)
    {
        foreach (SKPoint q in Points(at, n))
        {
            P(p).Line(q);
        }
        return Ok;
    }

    public static int GdipAddPathLine2I(nint p, Point* at, int n)
    {
        foreach (SKPoint q in Points(at, n))
        {
            P(p).Line(q);
        }
        return Ok;
    }

    public static int GdipAddPathArc(nint p, float x, float y, float w, float h, float start, float sweep)
    {
        const float Round = 360;
        P(p).Arc(SKRect.Create(x, y, w, h), start, sweep);
        if (MathF.Abs(sweep) >= Round)
        {
            P(p).Close();
        }
        return Ok;
    }

    public static int GdipAddPathBezier(nint p, float a, float b, float c, float d, float e, float f, float g, float h)
    {
        P(p).Line(new SKPoint(a, b));
        P(p).Curve(new SKPoint(c, d), new SKPoint(e, f), new SKPoint(g, h));
        return Ok;
    }

    public static int GdipAddPathBeziers(nint p, PointF* at, int n)
    {
        P(p).Beziers(Points(at, n));
        return Ok;
    }

    public static int GdipAddPathBeziersI(nint p, Point* at, int n)
    {
        P(p).Beziers(Points(at, n));
        return Ok;
    }

    public static int GdipAddPathRectangle(nint p, float x, float y, float w, float h)
    {
        P(p).Rect(SKRect.Create(x, y, w, h));
        return Ok;
    }

    public static int GdipAddPathRectangles(nint p, RectF* r, int n)
    {
        for (int i = 0; i < n; i++)
        {
            P(p).Rect(r[i]);
        }
        return Ok;
    }

    public static int GdipAddPathRectanglesI(nint p, RectI* r, int n)
    {
        for (int i = 0; i < n; i++)
        {
            P(p).Rect(r[i]);
        }
        return Ok;
    }

    public static int GdipAddPathEllipse(nint p, float x, float y, float w, float h)
    {
        P(p).Ellipse(SKRect.Create(x, y, w, h));
        return Ok;
    }

    public static int GdipAddPathPie(nint p, float x, float y, float w, float h, float start, float sweep)
    {
        P(p).Pie(SKRect.Create(x, y, w, h), start, sweep);
        return Ok;
    }

    public static int GdipAddPathPolygon(nint p, PointF* at, int n)
    {
        P(p).Polygon(Points(at, n));
        return Ok;
    }

    public static int GdipAddPathPolygonI(nint p, Point* at, int n)
    {
        P(p).Polygon(Points(at, n));
        return Ok;
    }

    /// <summary>A curve through points with the tension GDI+ takes where none is given.</summary>
    public const float Tension = 0.5f;

    public static int GdipAddPathCurve2(nint p, PointF* at, int n, float tension) => Curved(p, Points(at, n), tension, closed: false);
    public static int GdipAddPathCurve2I(nint p, Point* at, int n, float tension) => Curved(p, Points(at, n), tension, closed: false);
    public static int GdipAddPathCurve3(nint p, PointF* at, int n, int from, int parts, float tension) => Curved(p, Points(at, n), tension, closed: false, from, parts);
    public static int GdipAddPathCurve3I(nint p, Point* at, int n, int from, int parts, float tension) => Curved(p, Points(at, n), tension, closed: false, from, parts);
    public static int GdipAddPathClosedCurve2(nint p, PointF* at, int n, float tension) => Curved(p, Points(at, n), tension, closed: true);
    public static int GdipAddPathClosedCurve2I(nint p, Point* at, int n, float tension) => Curved(p, Points(at, n), tension, closed: true);

    private static int Curved(nint p, SKPoint[] points, float tension, bool closed, int from = 0, int parts = int.MaxValue)
    {
        if (closed)
        {
            P(p).Start();
        }
        P(p).Spline(points, tension, closed, from, parts);
        return Ok;
    }

    public static int GdipAddPathPath(nint p, nint other, int connect)
    {
        P(p).Add(P(other), connect != 0);
        return Ok;
    }

    public static int GdipGetPointCount(nint p, int* n) => Give(n, P(p).Points.Count);

    public static int GdipGetPathPoints(nint p, PointF* into, int n)
    {
        List<SKPoint> points = P(p).Points;
        for (int i = 0; i < Math.Min(n, points.Count); i++)
        {
            into[i] = points[i];
        }
        return Ok;
    }

    public static int GdipGetPathTypes(nint p, byte* into, int n)
    {
        CollectionsMarshal.AsSpan(P(p).Types)[..Math.Min(n, P(p).Types.Count)].CopyTo(new Span<byte>(into, n));
        return Ok;
    }

    /// <summary>Its points and their kinds written where its PathData says there is room (a count, the fill, each list's start).</summary>
    public static int GdipGetPathData(nint p, nint* data)
    {
        GpPath path = P(p);
        int* counted = (int*)data;
        GdipGetPathPoints(p, (PointF*)data[1], counted[0]);
        GdipGetPathTypes(p, (byte*)data[2], counted[0]);
        counted[0] = path.Points.Count;
        return Ok;
    }

    public static int GdipGetPathLastPoint(nint p, PointF* into) => Give(into, P(p).Points is { Count: > 0 } points ? points[^1] : default);

    public static int GdipReversePath(nint p)
    {
        P(p).Reverse();
        return Ok;
    }

    public static int GdipFlattenPath(nint p, nint m, float flatness)
    {
        P(p).Transform(GpMatrix.Of(m));
        P(p).Flatten(flatness);
        return Ok;
    }

    public static int GdipTransformPath(nint p, nint m)
    {
        P(p).Transform(GpMatrix.Of(m));
        return Ok;
    }

    public static int GdipGetPathWorldBounds(nint p, RectF* into, nint m, nint pen)
    {
        GpPath path = P(p).Clone();
        path.Transform(GpMatrix.Of(m));
        SKRect bounds = path.Bounds;
        if (Handles.Of<GpPen>(pen) is { } drawn)
        {
            // As far as a pointed join could reach, or a lone line's end.
            float reach = path.Points.Count > 2 ? drawn.Width / 2 * Math.Max(1, drawn.Miter) : drawn.Width;
            bounds.Inflate(reach, reach);
        }
        return Give(into, bounds);
    }

    public static int GdipIsVisiblePathPoint(nint p, float x, float y, nint g, int* visible)
    {
        return Give(visible, P(p).Holds(x, y) ? 1 : 0);
    }

    public static int GdipIsOutlineVisiblePathPoint(nint p, float x, float y, nint pen, nint g, int* visible)
    {
        using SKPath outline = Outlined(P(p), Of<GpPen>(pen));
        return Give(visible, outline.Contains(x, y) ? 1 : 0);
    }

    public static int GdipWidenPath(nint p, nint pen, nint m, float flatness)
    {
        const int Winding = 1;
        GpPath path = P(p);
        path.Transform(GpMatrix.Of(m));
        using SKPath outline = Outlined(path, Of<GpPen>(pen));
        path.Points.Clear();
        path.Types.Clear();
        path.Add(outline);
        return Set(path.Fill = Winding);
    }

    /// <summary>The path round all a pen draws along another.</summary>
    private static SKPath Outlined(GpPath path, GpPen pen)
    {
        using SKPath along = path.Skia();
        using SKPaint paint = pen.Paint(1);
        using SKPathBuilder outline = new();
        paint.GetFillPath(along, outline);
        return outline.Detach();
    }

    public static int GdipAddPathString(nint p, char* text, int length, nint family, int style, float em, RectF* area, nint format)
    {
        const int Pixel = 2;
        Words words = new(new GpFont(Of<GpFamily>(family), em, style, Pixel), Text(text, length), *area, Handles.Of<GpFormat>(format) ?? new GpFormat { IsNone = true }, em);
        words.Outline(P(p));
        return Ok;
    }
}
