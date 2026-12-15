using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A region as GDI+ keeps one: what it began as and what was combined into it, in its own units, worked out in a
/// Graphics' pixels when asked.</summary>
internal sealed class GpRegion
{
    /// <summary>How two are combined (CombineMode).</summary>
    public const int Replace = 0, Intersect = 1, Union = 2, Xor = 3, Exclude = 4, Complement = 5;

    /// <summary>The bounds GDI+ gives a region with no end.</summary>
    public static readonly SKRect Endless = new(-4194304, -4194304, 4194304, 4194304);

    private readonly List<(int Mode, object? What)> parts = [];

    public static GpRegion Of(object? what)
    {
        GpRegion region = new();
        region.parts.Add((Replace, what));
        return region;
    }

    /// <summary>Combines a rectangle, a path, another region or pixels; null for everything.</summary>
    public void Combine(int mode, object? what)
    {
        if (mode == Replace)
        {
            parts.Clear();
        }
        parts.Add((mode, what));
    }

    public void Transform(SKMatrix matrix)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            parts[i] = (parts[i].Mode, parts[i].What switch
            {
                SKRect area when matrix.SkewX == 0 && matrix.SkewY == 0 => matrix.MapRect(area),
                SKRect area => Mapped(PathOf(area), matrix),
                GpPath path => Mapped(path.Clone(), matrix),
                GpRegion region => Mapped(region.Clone(), matrix),
                SKRegion pixels => Painter.Moved(pixels, (int)matrix.TransX, (int)matrix.TransY),
                var other => other,
            });
        }
    }

    private static GpPath Mapped(GpPath path, SKMatrix matrix)
    {
        path.Transform(matrix);
        return path;
    }

    private static GpRegion Mapped(GpRegion region, SKMatrix matrix)
    {
        region.Transform(matrix);
        return region;
    }

    private static GpPath PathOf(SKRect area)
    {
        GpPath path = new();
        path.Rect(area);
        return path;
    }

    public GpRegion Clone()
    {
        GpRegion clone = new();
        clone.parts.AddRange(parts);
        return clone;
    }

    /// <summary>The rectangle it is, where it is one alone.</summary>
    public SKRect? Alone => parts is [(Replace, SKRect area)] ? area : null;

    /// <summary>Its pixels under a transform; null for a region with no end.</summary>
    public SKRegion? Pixels(SKMatrix matrix)
    {
        SKRegion? now = null;
        foreach ((int mode, object? what) in parts)
        {
            SKRegion? with = what switch
            {
                SKRect area => area.IsEmpty ? new SKRegion() : OfRect(area, matrix),
                GpPath path => OfPath(path, matrix),
                GpRegion region => region.Pixels(matrix),
                SKRegion pixels => Painter.Moved(pixels, (int)matrix.TransX, (int)matrix.TransY),
                _ => null,
            };
            now = Combined(now, with, mode);
        }
        return now;
    }

    /// <summary>Two regions of pixels combined, null the one with no end.</summary>
    public static SKRegion? Combined(SKRegion? now, SKRegion? with, int mode)
    {
        return mode switch
        {
            Replace => with is null ? null : new SKRegion(with),
            Intersect when now is null => with is null ? null : new SKRegion(with),
            Intersect => with is null ? new SKRegion(now!) : Op(now!, with, SKRegionOperation.Intersect),
            Union => now is null || with is null ? null : Op(now, with, SKRegionOperation.Union),
            Xor => Op(now ?? All(), with ?? All(), SKRegionOperation.XOR),
            Exclude => with is null ? new SKRegion() : Op(now ?? All(), with, SKRegionOperation.Difference),
            Complement => now is null ? new SKRegion() : Op(with ?? All(), now, SKRegionOperation.Difference),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "no way to combine regions"),
        };

        static SKRegion All() => new(SKRectI.Round(Endless));

        static SKRegion Op(SKRegion one, SKRegion other, SKRegionOperation operation)
        {
            SKRegion made = new(one);
            made.Op(other, operation);
            return made;
        }
    }

    /// <summary>The pixels a rectangle takes: those whose corner lies in it.</summary>
    private static SKRegion OfRect(SKRect area, SKMatrix matrix)
    {
        if (matrix.SkewX != 0 || matrix.SkewY != 0)
        {
            return OfPath(PathOf(area), matrix);
        }
        SKRect mapped = matrix.MapRect(area);
        return new SKRegion(new SKRectI(Edge(mapped.Left), Edge(mapped.Top), Edge(mapped.Right), Edge(mapped.Bottom)));

        static int Edge(float at) => (int)MathF.Ceiling(at);
    }

    private static SKRegion OfPath(GpPath path, SKMatrix matrix)
    {
        // GDI+ takes a pixel by its corner, Skia by its middle.
        const float Nudge = 0.49f;
        using SKPath outline = path.Skia();
        outline.Transform(matrix.PostConcat(SKMatrix.CreateTranslation(Nudge, Nudge)));
        SKRectI bounds = SKRectI.Ceiling(outline.TightBounds);
        bounds.Inflate(2, 2);
        SKRegion region = new();
        using SKRegion within = new(bounds);
        region.SetPath(outline, within);
        return region;
    }
}
