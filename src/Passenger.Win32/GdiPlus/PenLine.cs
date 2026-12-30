using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A path drawn with a pen, smooth or not: how it comes out depends on how many pixels a unit of its world has, as no line is thinner than one.</summary>
internal sealed class PenLine(GpPen pen, GpPath path, bool isSmooth, SKBlendMode blend)
{
    private bool IsClosed => path.Types is [.., var last] && (last & GpPath.Closes) != 0;

    /// <summary>Whether it lies inside what it goes round. One no wider than a pixel lies on the edge even so, smooth, as Windows has it.</summary>
    private bool IsInside(float scale) => pen.Alignment == GpPen.Inset && IsClosed && !(isSmooth && pen.Width * scale <= 1);

    /// <summary>Whether it is moved to where GDI+ takes a pixel's middle to lie.</summary>
    public bool IsNudged(float scale) => isSmooth || !IsInside(scale);

    /// <summary>The same with a pen and a path of its own, as the program changes or frees those it gave.</summary>
    public PenLine Kept() => new(pen.Clone(), path.Clone(), isSmooth, blend);

    /// <summary>What it is drawn with, at a unit to a pixel.</summary>
    public SKPaint Paint
    {
        get
        {
            SKPaint paint = pen.Paint(1);
            paint.BlendMode = blend;
            return paint;
        }
    }

    /// <summary>The pixels it takes where it is a pixel wide, of one color, and goes across and down alone; null for any other.</summary>
    public SKPath? Pixels(SKMatrix matrix, float nudge, float scale)
    {
        using SKPaint paint = pen.Paint(scale);
        if (isSmooth || pen.Width * scale > 1 || pen.DashStyle != 0 || paint.Shader is not null || IsInside(scale) || !Ends.AreSimple(pen) || path.Types.Any(type => (type & GpPath.KindMask) > GpPath.LineKind))
        {
            return null;
        }
        List<(SKPoint, SKPoint)> lines = [];
        SKPoint first = default, before = default;
        for (int i = 0; i < path.Types.Count; i++)
        {
            SKPoint at = matrix.MapPoint(path.Points[i]) + new SKPoint(nudge, nudge);
            if ((path.Types[i] & GpPath.KindMask) == GpPath.StartKind)
            {
                (first, before) = (at, at);
                continue;
            }
            lines.Add((before, at));
            before = at;
            if ((path.Types[i] & GpPath.Closes) != 0)
            {
                lines.Add((at, first));
            }
        }
        return ThinLines.Of([.. lines], hasLast: true);
    }

    public void Draw(SKCanvas canvas, float scale)
    {
        const float Thin = 1.5f;
        using SKPath outline = path.Skia();
        using SKPaint paint = pen.Paint(scale);
        (paint.IsAntialias, paint.BlendMode) = (isSmooth, blend);
        if (!isSmooth && pen.Width * scale <= Thin && !IsClosed && pen.StartCap == 0 && pen.DashStyle == 0)
        {
            // A thin line takes its last pixel too.
            paint.StrokeCap = SKStrokeCap.Square;
        }
        if (IsInside(scale))
        {
            // Twice as wide and cut to what it goes round, its inner half is left.
            paint.StrokeWidth *= 2;
            canvas.ClipPath(outline, SKClipOperation.Intersect, isSmooth);
            canvas.DrawPath(outline, paint);
            return;
        }
        if (Ends.AreSimple(pen))
        {
            canvas.DrawPath(outline, paint);
            return;
        }
        using SKPath cut = Ends.Shortened(path, pen, paint.StrokeWidth).Skia();
        canvas.DrawPath(cut, paint);
        Ends.Draw(canvas, path, pen, paint.StrokeWidth, paint);
    }
}
