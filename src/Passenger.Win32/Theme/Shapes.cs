using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The shapes the theme's parts and the system's own controls are drawn in, sharp at any scale.</summary>
internal static class Shapes
{
    /// <summary>The dotted line round what the keys are at: each other pixel's color turned into its opposite, counted from its control's corner.</summary>
    /// <param name="between">What the pixels between are turned by, as a tree's are by the color of what is chosen; null for none.</param>
    public static void Dotted(SKCanvas canvas, SKRect area, SKColor? between = null)
    {
        const float Middle = 0.5f;
        (int left, int top, int across, int down) = ((int)area.Left, (int)area.Top, (int)area.Width - 1, (int)area.Height - 1);
        List<SKPoint> dots = [], others = [];
        for (int x = 0; x <= across; x++)
        {
            Add(x, 0);
            Add(x, down);
        }
        for (int y = 1; y < down; y++)
        {
            Add(0, y);
            Add(across, y);
        }
        using SKPaint paint = new() { Color = SKColors.White, BlendMode = SKBlendMode.Difference, StrokeWidth = 1 };
        canvas.DrawPoints(SKPointMode.Points, [.. dots], paint);
        if (between is { } color)
        {
            paint.Color = color;
            canvas.DrawPoints(SKPointMode.Points, [.. others], paint);
        }

        void Add(int x, int y) => (((left + x + top + y) & 1) != 0 ? dots : others).Add(new SKPoint(left + x + Middle, top + y + Middle));
    }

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
