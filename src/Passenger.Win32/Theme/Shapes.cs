using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The shapes the theme's parts and the system's own controls are drawn in, sharp at any scale.</summary>
internal static class Shapes
{
    /// <summary>A rectangle filled, then lined along its inside; either left out where its color is 0.</summary>
    public static void Box(SKCanvas canvas, SKRect at, uint fill, uint edge = 0, float width = 1)
    {
        using SKPaint paint = new() { Color = new SKColor(fill) };
        if (fill != 0)
        {
            canvas.DrawRect(at, paint);
        }
        if (edge != 0)
        {
            paint.Color = new SKColor(edge);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = width;
            at.Inflate(-width / 2, -width / 2);
            canvas.DrawRect(at, paint);
        }
    }

    /// <summary>A box with round corners, its lowest line of a color of its own.</summary>
    public static void Rounded(SKCanvas canvas, SKRect at, float radius, uint fill, uint edge, uint foot)
    {
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(fill) };
        canvas.DrawRoundRect(at, radius, radius, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = new SKColor(edge);
        SKRect line = at;
        line.Inflate(-0.5f, -0.5f);
        float inner = Math.Max(0, radius - 0.5f);
        canvas.DrawRoundRect(line, inner, inner, paint);
        if (foot != edge)
        {
            canvas.Save();
            canvas.ClipRect(new SKRect(at.Left + (radius / 2), at.Bottom - 1, at.Right - (radius / 2), at.Bottom));
            paint.Color = new SKColor(foot);
            canvas.DrawRoundRect(line, inner, inner, paint);
            canvas.Restore();
        }
    }

    /// <summary>A drop-down's arrow, two lines meeting below, so far from a box's right side.</summary>
    public static void Chevron(SKCanvas canvas, SKRect at, uint color, float width)
    {
        const float FromRight = 8;
        (float x, float y) = (MathF.Floor(at.Right) - FromRight, MathF.Round(at.MidY) - 1);
        Line(canvas, color, width, [new(x - 4, y - 1.5f), new(x, y + 2.5f), new(x + 4, y - 1.5f)]);
    }

    /// <summary>A line through points.</summary>
    public static void Line(SKCanvas canvas, uint color, float width, ReadOnlySpan<SKPoint> points)
    {
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(color), Style = SKPaintStyle.Stroke, StrokeWidth = width };
        using SKPathBuilder line = new();
        line.AddPoly(points, false);
        using SKPath path = line.Detach();
        canvas.DrawPath(path, paint);
    }

    /// <summary>A shape of straight sides, filled.</summary>
    public static void Polygon(SKCanvas canvas, uint color, ReadOnlySpan<SKPoint> corners)
    {
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(color) };
        using SKPathBuilder shape = new();
        shape.AddPoly(corners, true);
        using SKPath path = shape.Detach();
        canvas.DrawPath(path, paint);
    }

    /// <summary>A scroll or spin button's arrow in the middle of a box, pointing up, down, left or right.</summary>
    public static void Arrow(SKCanvas canvas, SKRect at, Pointing way, uint color, float half = 3)
    {
        float deep = half * 0.6f;
        (float x, float y) = (at.MidX, at.MidY);
        SKPoint[] points = way switch
        {
            Pointing.Up => [new(x - half, y + deep), new(x + half, y + deep), new(x, y - deep)],
            Pointing.Down => [new(x - half, y - deep), new(x + half, y - deep), new(x, y + deep)],
            Pointing.Left => [new(x + deep, y - half), new(x + deep, y + half), new(x - deep, y)],
            _ => [new(x - deep, y - half), new(x - deep, y + half), new(x + deep, y)],
        };
        Polygon(canvas, color, points);
    }
}

internal enum Pointing
{
    Up,
    Down,
    Left,
    Right,
}
