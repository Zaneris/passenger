using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Lines a pixel of the program's wide, on a screen whose scale is no whole number: each takes its whole pixels there, as what is filled beside it begins only after them. Drawn as
/// thin as they are they'd leave dots that nobody paints, through which the desktop is seen.</summary>
internal static class ThinLines
{
    /// <summary>Whether a surface has parts of its own pixels at the edges of the program's.</summary>
    public static bool IsBetween(Surface surface) => surface.Recording is null && surface.Scale != MathF.Floor(surface.Scale);

    /// <summary>The pixels of straight lines from corner to corner, across or down; null where one is neither.</summary>
    /// <param name="hasLast">Whether each takes the pixel it ends on.</param>
    public static SKPath? Of(ReadOnlySpan<(SKPoint From, SKPoint To)> lines, bool hasLast)
    {
        const float Straight = 0.01f;
        using SKPathBuilder pixels = new();
        foreach ((SKPoint from, SKPoint to) in lines)
        {
            if (Math.Abs(from.X - to.X) > Straight && Math.Abs(from.Y - to.Y) > Straight)
            {
                return null;
            }
            (float x, float y, float endX, float endY) = (MathF.Floor(from.X), MathF.Floor(from.Y), MathF.Floor(to.X), MathF.Floor(to.Y));
            if (!hasLast)
            {
                if (x == endX && y == endY)
                {
                    continue;
                }
                (endX, endY) = (endX - Math.Sign(endX - x), endY - Math.Sign(endY - y));
            }
            pixels.AddRect(new SKRect(Math.Min(x, endX), Math.Min(y, endY), Math.Max(x, endX) + 1, Math.Max(y, endY) + 1));
        }
        return pixels.Detach();
    }

    /// <summary>The paint of a line as one that fills.</summary>
    public static void Fill(SKCanvas canvas, SKPath pixels, SKPaint line)
    {
        using SKPaint fill = line.Clone();
        (fill.Style, fill.IsAntialias) = (SKPaintStyle.Fill, false);
        canvas.DrawPath(pixels, fill);
    }
}
