using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>What GDI+ draws with a brush or a pen.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class DrawingCalls
{
    public static int GdipGraphicsClear(nint g, uint argb)
    {
        GpGraphics graphics = G(g);
        using SKPaint paint = new() { Color = new SKColor(argb), BlendMode = SKBlendMode.Src };
        using SKRegion? drawn = graphics.Drawn;
        using SKRegion? clip = drawn is null ? null : Painter.Moved(drawn, graphics.X, graphics.Y);
        graphics.Surface.Draw(clip, 0, 0, canvas => canvas.DrawPaint(paint));
        return Ok;
    }

    private static int Fill(nint g, nint b, Action<SKCanvas, SKPaint> draw)
    {
        using SKPaint paint = Of<GpBrush>(b).Paint();
        G(g).Draw(paint, canvas => draw(canvas, paint));
        return Ok;
    }

    private static int Fill(nint g, nint b, GpPath path)
    {
        using SKPath outline = path.Skia();
        return Fill(g, b, (canvas, paint) => canvas.DrawPath(outline, paint));
    }

    private static int Fill(nint g, nint b, IEnumerable<SKRect> areas) => Fill(g, b, (canvas, paint) =>
    {
        foreach (SKRect area in areas)
        {
            canvas.DrawRect(area, paint);
        }
    });

    private static int Stroke(nint g, nint pen, GpPath path)
    {
        GpGraphics graphics = G(g);
        GpPen with = Of<GpPen>(pen);
        SKMatrix matrix = graphics.Matrix;
        float scale = MathF.Sqrt(MathF.Abs((matrix.ScaleX * matrix.ScaleY) - (matrix.SkewX * matrix.SkewY)));
        using SKPath outline = path.Skia();
        using SKPaint paint = with.Paint(scale);
        bool closed = path.Types is [.., var last] && (last & GpPath.Closes) != 0;
        if (!graphics.IsSmooth && with.Width * scale <= 1.5f && !closed && with.StartCap == 0 && with.DashStyle == 0)
        {
            // A thin line takes its last pixel too.
            paint.StrokeCap = SKStrokeCap.Square;
        }
        // One no wider than a pixel lies on the edge even so, smooth, as Windows has it.
        if (with.Alignment == GpPen.Inset && closed && !(graphics.IsSmooth && with.Width * scale <= 1))
        {
            // Twice as wide and cut to what it goes round, its inner half is left.
            paint.StrokeWidth *= 2;
            graphics.Draw(paint, canvas =>
            {
                canvas.ClipPath(outline, SKClipOperation.Intersect, graphics.IsSmooth);
                canvas.DrawPath(outline, paint);
            }, nudged: graphics.IsSmooth);
            return Ok;
        }
        if (Ends.AreSimple(with))
        {
            graphics.Draw(paint, canvas => canvas.DrawPath(outline, paint));
            return Ok;
        }
        using SKPath cut = Ends.Shortened(path, with, paint.StrokeWidth).Skia();
        graphics.Draw(paint, canvas =>
        {
            canvas.DrawPath(cut, paint);
            Ends.Draw(canvas, path, with, paint.StrokeWidth, paint);
        });
        return Ok;
    }

    private static GpPath Path(Action<GpPath> make, int fill = 0)
    {
        GpPath path = new() { Fill = fill };
        make(path);
        return path;
    }

    private static GpPath Lines(params SKPoint[] points) => Path(path => Array.ForEach(points, path.Line));

    private static SKRect[] Areas(RectF* areas, int n)
    {
        SKRect[] made = new SKRect[n];
        for (int i = 0; i < n; i++)
        {
            made[i] = areas[i];
        }
        return made;
    }

    private static SKRect[] Areas(RectI* areas, int n)
    {
        SKRect[] made = new SKRect[n];
        for (int i = 0; i < n; i++)
        {
            made[i] = areas[i];
        }
        return made;
    }

    public static int GdipFillRectangle(nint g, nint b, float x, float y, float w, float h) => Fill(g, b, [SKRect.Create(x, y, w, h)]);
    public static int GdipFillRectangleI(nint g, nint b, int x, int y, int w, int h) => Fill(g, b, [SKRect.Create(x, y, w, h)]);
    public static int GdipFillRectangles(nint g, nint b, RectF* areas, int n) => Fill(g, b, Areas(areas, n));
    public static int GdipFillRectanglesI(nint g, nint b, RectI* areas, int n) => Fill(g, b, Areas(areas, n));
    public static int GdipFillEllipse(nint g, nint b, float x, float y, float w, float h) => Fill(g, b, Path(path => path.Ellipse(SKRect.Create(x, y, w, h))));
    public static int GdipFillEllipseI(nint g, nint b, int x, int y, int w, int h) => GdipFillEllipse(g, b, x, y, w, h);
    public static int GdipFillPath(nint g, nint b, nint p) => Fill(g, b, P(p));
    public static int GdipFillPie(nint g, nint b, float x, float y, float w, float h, float start, float sweep) => Fill(g, b, Path(path => path.Pie(SKRect.Create(x, y, w, h), start, sweep)));
    public static int GdipFillPolygon(nint g, nint b, PointF* at, int n, int fill) => Polygon(g, b, Points(at, n), fill);
    public static int GdipFillPolygonI(nint g, nint b, Point* at, int n, int fill) => Polygon(g, b, Points(at, n), fill);
    public static int GdipFillClosedCurve(nint g, nint b, PointF* at, int n) => Closed(g, b, Points(at, n), PathCalls.Tension, 0);
    public static int GdipFillClosedCurveI(nint g, nint b, Point* at, int n) => Closed(g, b, Points(at, n), PathCalls.Tension, 0);
    public static int GdipFillClosedCurve2(nint g, nint b, PointF* at, int n, float tension, int fill) => Closed(g, b, Points(at, n), tension, fill);
    public static int GdipFillClosedCurve2I(nint g, nint b, Point* at, int n, float tension, int fill) => Closed(g, b, Points(at, n), tension, fill);

    private static int Polygon(nint g, nint b, SKPoint[] points, int fill) => Fill(g, b, Path(path => path.Polygon(points), fill));

    private static int Closed(nint g, nint b, SKPoint[] points, float tension, int fill) => Fill(g, b, Path(path => path.Spline(points, tension, closed: true), fill));

    public static int GdipFillRegion(nint g, nint b, nint r)
    {
        GpGraphics graphics = G(g);
        SKRegion? pixels = GpRegion.Combined(graphics.Drawn, R(r).Pixels(graphics.Matrix), GpRegion.Intersect);
        using SKPaint paint = Of<GpBrush>(b).Paint();
        using SKRegion? clip = pixels is null ? null : Painter.Moved(pixels, graphics.X, graphics.Y);
        graphics.Surface.Draw(clip, graphics.X, graphics.Y, canvas =>
        {
            SKMatrix matrix = graphics.Matrix;
            canvas.Concat(in matrix);
            canvas.DrawPaint(paint);
        });
        return Ok;
    }

    public static int GdipDrawLine(nint g, nint pen, float a, float b, float c, float d) => Stroke(g, pen, Lines(new SKPoint(a, b), new SKPoint(c, d)));
    public static int GdipDrawLineI(nint g, nint pen, int a, int b, int c, int d) => Stroke(g, pen, Lines(new SKPoint(a, b), new SKPoint(c, d)));
    public static int GdipDrawLines(nint g, nint pen, PointF* at, int n) => Stroke(g, pen, Lines(Points(at, n)));
    public static int GdipDrawLinesI(nint g, nint pen, Point* at, int n) => Stroke(g, pen, Lines(Points(at, n)));
    public static int GdipDrawRectangle(nint g, nint pen, float x, float y, float w, float h) => Boxes(g, pen, [SKRect.Create(x, y, w, h)]);
    public static int GdipDrawRectangleI(nint g, nint pen, int x, int y, int w, int h) => Boxes(g, pen, [SKRect.Create(x, y, w, h)]);
    public static int GdipDrawRectangles(nint g, nint pen, RectF* areas, int n) => Boxes(g, pen, Areas(areas, n));
    public static int GdipDrawRectanglesI(nint g, nint pen, RectI* areas, int n) => Boxes(g, pen, Areas(areas, n));

    private static int Boxes(nint g, nint pen, SKRect[] areas)
    {
        foreach (SKRect area in areas)
        {
            // Up its left side first, the way its dashes run.
            Outline(g, pen, [new(area.Left, area.Bottom), new(area.Left, area.Top), new(area.Right, area.Top), new(area.Right, area.Bottom)]);
        }
        return Ok;
    }

    public static int GdipDrawEllipse(nint g, nint pen, float x, float y, float w, float h) => Stroke(g, pen, Path(path => path.Ellipse(SKRect.Create(x, y, w, h))));
    public static int GdipDrawEllipseI(nint g, nint pen, int x, int y, int w, int h) => GdipDrawEllipse(g, pen, x, y, w, h);
    public static int GdipDrawArc(nint g, nint pen, float x, float y, float w, float h, float start, float sweep) => Stroke(g, pen, Path(path => path.Arc(SKRect.Create(x, y, w, h), start, sweep)));
    public static int GdipDrawPie(nint g, nint pen, float x, float y, float w, float h, float start, float sweep) => Stroke(g, pen, Path(path => path.Pie(SKRect.Create(x, y, w, h), start, sweep)));
    public static int GdipDrawPath(nint g, nint pen, nint p) => Stroke(g, pen, P(p));
    public static int GdipDrawPolygon(nint g, nint pen, PointF* at, int n) => Outline(g, pen, Points(at, n));
    public static int GdipDrawPolygonI(nint g, nint pen, Point* at, int n) => Outline(g, pen, Points(at, n));

    private static int Outline(nint g, nint pen, SKPoint[] points) => Stroke(g, pen, Path(path => path.Polygon(points)));

    public static int GdipDrawBezier(nint g, nint pen, float a, float b, float c, float d, float e, float f, float h, float i) =>
        Beziers(g, pen, [new SKPoint(a, b), new SKPoint(c, d), new SKPoint(e, f), new SKPoint(h, i)]);

    public static int GdipDrawBeziers(nint g, nint pen, PointF* at, int n) => Beziers(g, pen, Points(at, n));
    public static int GdipDrawBeziersI(nint g, nint pen, Point* at, int n) => Beziers(g, pen, Points(at, n));

    private static int Beziers(nint g, nint pen, SKPoint[] points) => Stroke(g, pen, Path(path => path.Beziers(points)));

    public static int GdipDrawCurve(nint g, nint pen, PointF* at, int n) => Curve(g, pen, Points(at, n), PathCalls.Tension);
    public static int GdipDrawCurveI(nint g, nint pen, Point* at, int n) => Curve(g, pen, Points(at, n), PathCalls.Tension);
    public static int GdipDrawCurve2(nint g, nint pen, PointF* at, int n, float tension) => Curve(g, pen, Points(at, n), tension);
    public static int GdipDrawCurve2I(nint g, nint pen, Point* at, int n, float tension) => Curve(g, pen, Points(at, n), tension);
    public static int GdipDrawCurve3(nint g, nint pen, PointF* at, int n, int from, int parts, float tension) => Curve(g, pen, Points(at, n), tension, from, parts);
    public static int GdipDrawCurve3I(nint g, nint pen, Point* at, int n, int from, int parts, float tension) => Curve(g, pen, Points(at, n), tension, from, parts);
    public static int GdipDrawClosedCurve(nint g, nint pen, PointF* at, int n) => Round(g, pen, Points(at, n), PathCalls.Tension);
    public static int GdipDrawClosedCurveI(nint g, nint pen, Point* at, int n) => Round(g, pen, Points(at, n), PathCalls.Tension);
    public static int GdipDrawClosedCurve2(nint g, nint pen, PointF* at, int n, float tension) => Round(g, pen, Points(at, n), tension);
    public static int GdipDrawClosedCurve2I(nint g, nint pen, Point* at, int n, float tension) => Round(g, pen, Points(at, n), tension);

    private static int Curve(nint g, nint pen, SKPoint[] points, float tension, int from = 0, int parts = int.MaxValue) => Stroke(g, pen, Path(path => path.Spline(points, tension, closed: false, from, parts)));

    private static int Round(nint g, nint pen, SKPoint[] points, float tension) => Stroke(g, pen, Path(path => path.Spline(points, tension, closed: true)));
}
