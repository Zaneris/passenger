using System.Numerics;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What becomes of the pixels drawn on, a source's and a brush's, bit by bit: for each of the eight ways their bits can stand to one another the operation's own byte (the third of
/// its number) says whether the bit that comes of it is set.</summary>
internal static class RasterOperations
{
    private static byte CodeOf(uint operation) => (byte)(operation >> 16);

    /// <summary>Whether what comes of an operation is another where the brush, or the source, is another.</summary>
    public static bool AsksBrush(uint operation) => ((CodeOf(operation) >> 4) & 0x0F) != (CodeOf(operation) & 0x0F);

    public static bool AsksSource(uint operation) => ((CodeOf(operation) >> 2) & 0x33) != (CodeOf(operation) & 0x33);

    /// <summary>Draws what comes of an operation in an area, a source laid out over it by <paramref name="lay"/> where it has one.</summary>
    public static void Draw(DeviceContext to, Rect area, uint operation, Action<DeviceContext, Point>? lay)
    {
        Rect seen = Seen(to, new Rect(Math.Min(area.Left, area.Right), Math.Min(area.Top, area.Bottom), Math.Max(area.Left, area.Right), Math.Max(area.Top, area.Bottom)));
        if (seen.Width <= 0 || seen.Height <= 0)
        {
            return;
        }
        // Each in pixels of its own, as fine as those drawn on are, and none of the three but where it is seen.
        using Surface there = Surface.Of(seen.Width, seen.Height, to.Surface.Scale, opaque: true), from = Surface.Of(seen.Width, seen.Height, to.Surface.Scale, opaque: true),
            by = Surface.Of(seen.Width, seen.Height, to.Surface.Scale, opaque: true);
        DeviceContext made = new(there, 0, 0, null);
        Drawing.Copy(made, new Rect(0, 0, seen.Width, seen.Height), to, seen);
        lay?.Invoke(new DeviceContext(from, 0, 0, null), new Point(-seen.Left, -seen.Top));
        if (Handles.Of<GdiBrush>(to.State.Brush) is { IsHollow: false } brush && AsksBrush(operation))
        {
            using SKPaint paint = to.PaintOf(brush);
            by.Draw(null, -seen.Left, -seen.Top, canvas => canvas.DrawRect(seen, paint));
        }
        (int wide, int high) = (there.Bitmap.Width, there.Bitmap.Height);
        (uint[] sources, uint[] brushes) = (PixelRows.Part(from.Bitmap, 0, 0, wide, high), PixelRows.Part(by.Bitmap, 0, 0, wide, high));
        PixelRows.Change(there.Bitmap, (y, pixels) => Combine(pixels, sources.AsSpan(y * wide, wide), brushes.AsSpan(y * wide, wide), CodeOf(operation)));
        Drawing.Copy(to, seen, made, new Rect(0, 0, seen.Width, seen.Height));
    }

    /// <summary>What of an area can be seen of what is drawn there.</summary>
    private static Rect Seen(DeviceContext to, Rect area)
    {
        Rect whole = new(-to.Offset.X, -to.Offset.Y, to.Surface.Width - to.Offset.X, to.Surface.Height - to.Offset.Y);
        if (to.Clip is { } clip)
        {
            SKRectI bounds = clip.Bounds;
            whole = new Rect(Math.Max(whole.Left, bounds.Left - to.Offset.X), Math.Max(whole.Top, bounds.Top - to.Offset.Y), Math.Min(whole.Right, bounds.Right - to.Offset.X), Math.Min(whole.Bottom, bounds.Bottom - to.Offset.Y));
        }
        return new Rect(Math.Max(area.Left, whole.Left), Math.Max(area.Top, whole.Top), Math.Min(area.Right, whole.Right), Math.Min(area.Bottom, whole.Bottom));
    }

    /// <summary>Each pixel of a row, the two rows beside it taken with it.</summary>
    internal static void Combine(Span<uint> pixels, ReadOnlySpan<uint> sources, ReadOnlySpan<uint> brushes, byte code)
    {
        const uint Solid = 0xFF000000;
        for (int i = 0; i < pixels.Length; i++)
        {
            (uint d, uint s, uint p, uint made) = (pixels[i], sources[i], brushes[i], 0);
            for (int rest = code; rest != 0; rest &= rest - 1)
            {
                int way = BitOperations.TrailingZeroCount(rest);
                made |= ((way & 4) != 0 ? p : ~p) & ((way & 2) != 0 ? s : ~s) & ((way & 1) != 0 ? d : ~d);
            }
            pixels[i] = made | Solid;
        }
    }
}
