using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A line's end of a program's own: an arrow so wide and long, or a path filled or drawn, in widths of its line. It points
/// up from the line's end, which is its origin.</summary>
internal sealed class GpCap
{
    /// <summary>CustomLineCapType: any, or an arrow.</summary>
    public const int Plain = 0, ArrowKind = 1;

    public int Kind { get; init; }
    public GpPath? Filled { get; init; }
    public GpPath? Drawn { get; init; }
    public int Base { get; set; }
    public float Inset { get; set; }
    public int StartCap { get; set; }
    public int EndCap { get; set; }
    public int Join { get; set; }
    public float Scale { get; set; } = 1;

    /// <summary>An arrow's, its middle pushed in toward its point, and whether it is filled.</summary>
    public float Width { get; set; }
    public float Height { get; set; }
    public float Middle { get; set; }
    public bool IsFilled { get; set; }

    public GpCap Clone() => (GpCap)MemberwiseClone();

    /// <summary>How much of the line it takes the place of, in widths of it.</summary>
    public float Taken => Kind == ArrowKind ? (IsFilled ? Height - Middle : 0) * Scale : Inset * Scale;

    public (GpPath Shape, bool Filled) Outline()
    {
        if (Kind != ArrowKind)
        {
            return Filled is not null ? (Filled, true) : (Drawn ?? new GpPath(), false);
        }
        GpPath arrow = new();
        arrow.Line(new SKPoint(-Width / 2, -Height));
        arrow.Line(new SKPoint(0, 0));
        arrow.Line(new SKPoint(Width / 2, -Height));
        if (IsFilled)
        {
            arrow.Line(new SKPoint(0, Middle - Height));
            arrow.Close();
        }
        return (arrow, IsFilled);
    }
}

/// <summary>The ends of a pen's lines drawn: each figure left open has one where it begins and one where it ends.</summary>
internal static class Ends
{
    /// <summary>LineCap: flat, the simple ones, the anchors, which are wider than their line, and a program's own.</summary>
    public const int Flat = 0, Square = 1, Round = 2, Triangle = 3, SquareAnchor = 0x11, RoundAnchor = 0x12, DiamondAnchor = 0x13, ArrowAnchor = 0x14, Own = 0xFF;

    /// <summary>Whether Skia's own ends do for a pen: the same at both, and none it does not have.</summary>
    public static bool AreSimple(GpPen pen) => pen.StartCap == pen.EndCap && pen.StartCap is Flat or Square or Round;

    /// <summary>How much of a line its end takes the place of, in widths of it: an arrow ends in a point, past which the line would
    /// show.</summary>
    private static float Taken(int cap, GpCap? own) => cap switch { ArrowAnchor => ArrowLong, Own => own?.Taken ?? 0, _ => 0 };

    /// <summary>The anchors' sizes, in widths of their line.</summary>
    private const float SquareSide = 1.5f, RoundAcross = 2, DiamondAcross = 2, ArrowWide = 2, ArrowLong = 1.75f;

    /// <summary>A path with its open figures' lines cut back by what their ends take.</summary>
    public static GpPath Shortened(GpPath path, GpPen pen, float width)
    {
        (float start, float end) = (Taken(pen.StartCap, pen.OwnStart) * width, Taken(pen.EndCap, pen.OwnEnd) * width);
        if (start == 0 && end == 0)
        {
            return path;
        }
        GpPath cut = path.Clone();
        foreach ((int first, int last) in OpenFigures(path))
        {
            cut.Points[first] = Back(path.Points[first], path.Points[first + 1], start);
            cut.Points[last] = Back(path.Points[last], path.Points[last - 1], end);
        }
        return cut;

        static SKPoint Back(SKPoint from, SKPoint toward, float by)
        {
            SKPoint along = toward - from;
            return along.Length <= by ? from : new SKPoint(from.X + (along.X * by / along.Length), from.Y + (along.Y * by / along.Length));
        }
    }

    /// <summary>The first and the last point of each figure that is not closed and goes somewhere.</summary>
    private static IEnumerable<(int First, int Last)> OpenFigures(GpPath path)
    {
        int first = 0;
        for (int i = 1; i <= path.Points.Count; i++)
        {
            if (i == path.Points.Count || (path.Types[i] & GpPath.KindMask) == GpPath.StartKind)
            {
                if (i - 1 > first && (path.Types[i - 1] & GpPath.Closes) == 0)
                {
                    yield return (first, i - 1);
                }
                first = i;
            }
        }
    }

    public static void Draw(SKCanvas canvas, GpPath path, GpPen pen, float width, SKPaint paint)
    {
        foreach ((int first, int last) in OpenFigures(path))
        {
            Draw(canvas, pen.StartCap, pen.OwnStart, path.Points[first], path.Points[first + 1], width, paint);
            Draw(canvas, pen.EndCap, pen.OwnEnd, path.Points[last], path.Points[last - 1], width, paint);
        }
    }

    private static void Draw(SKCanvas canvas, int cap, GpCap? own, SKPoint at, SKPoint from, float width, SKPaint paint)
    {
        if (cap == Flat || at == from)
        {
            return;
        }
        canvas.Save();
        canvas.Translate(at);
        // Turned so the line comes from above and its end points down.
        canvas.RotateRadians(MathF.Atan2(at.Y - from.Y, at.X - from.X) - (MathF.PI / 2));
        canvas.Scale(width);
        using SKPaint fill = paint.Clone();
        (fill.Style, fill.PathEffect) = (SKPaintStyle.Fill, null);
        switch (cap)
        {
            case Square:
                canvas.DrawRect(new SKRect(-0.5f, -0.01f, 0.5f, 0.5f), fill);
                break;
            case Round:
                canvas.DrawArc(new SKRect(-0.5f, -0.5f, 0.5f, 0.5f), 0, 180, useCenter: true, fill);
                break;
            case Triangle:
                Polygon(new(-0.5f, 0), new(0, 0.5f), new(0.5f, 0));
                break;
            case SquareAnchor:
                canvas.DrawRect(new SKRect(-SquareSide / 2, -SquareSide / 2, SquareSide / 2, SquareSide / 2), fill);
                break;
            case RoundAnchor:
                canvas.DrawCircle(0, 0, RoundAcross / 2, fill);
                break;
            case DiamondAnchor:
                Polygon(new(0, -DiamondAcross / 2), new(DiamondAcross / 2, 0), new(0, DiamondAcross / 2), new(-DiamondAcross / 2, 0));
                break;
            case ArrowAnchor:
                Polygon(new(-ArrowWide / 2, -ArrowLong), new(ArrowWide / 2, -ArrowLong), new(0, 0));
                break;
            case Own when own is not null:
                (GpPath shape, bool filled) = own.Outline();
                canvas.Scale(own.Scale);
                if (!filled)
                {
                    (fill.Style, fill.StrokeWidth) = (SKPaintStyle.Stroke, 1);
                }
                using (SKPath outline = shape.Skia())
                {
                    canvas.DrawPath(outline, fill);
                }
                break;
        }
        canvas.Restore();

        void Polygon(params ReadOnlySpan<SKPoint> points)
        {
            using SKPathBuilder shape = new();
            shape.AddPoly(points, close: true);
            using SKPath path = shape.Detach();
            canvas.DrawPath(path, fill);
        }
    }
}
