using SkiaSharp;

namespace Passenger.Win32;

/// <summary>An object chosen into a device context.</summary>
internal abstract class GdiObject
{
    /// <summary>One of the system's own, never deleted.</summary>
    public bool IsStock { get; init; }
}

internal sealed class GdiBrush(SKColor color) : GdiObject, IGivenBack
{
    public void GivenBack()
    {
        if (Pattern is not null)
        {
            PixelWeight.Free(Pattern);
        }
    }

    public SKColor Color { get; } = color;

    /// <summary>One that paints nothing (BS_NULL).</summary>
    public bool IsHollow { get; init; }

    /// <summary>The bitmap it repeats in place of a color, its own copy.</summary>
    public SKBitmap? Pattern { get; init; }

    /// <summary>The kind of lines its pattern is (HS_), over the ground of what is drawn on where that is asked to be filled; none for another pattern.</summary>
    public int? Hatch { get; init; }

    public bool IsHatch => Hatch is not null;

    /// <summary>Whether its pattern is of one bit a pixel, which is drawn in the two colors of what is drawn on.</summary>
    public bool IsOfTwo { get; init; }

    /// <summary>The bitmap it was made of, as its description names it.</summary>
    public nint PatternHandle { get; init; }

    /// <summary>Its paint, a pattern's laid from an origin.</summary>
    public SKPaint Paint(Point origin = default) => Pattern is null ? new SKPaint { Color = Color, IsAntialias = false }
        : new SKPaint { Shader = SKShader.CreateBitmap(Pattern, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, SKMatrix.CreateTranslation(origin.X, origin.Y)), IsAntialias = false };
}

internal sealed class GdiPen(int style, int width, SKColor color) : GdiObject
{
    private const int StyleMask = 0xF, Dash = 1, Dot = 2, DashDot = 3, DashDotDot = 4, Null = 5;

    public int Style { get; } = style;
    public int Width { get; } = width;
    public SKColor Color { get; } = color;
    public bool IsNull => (Style & StyleMask) == Null;

    /// <summary>Its stroke; only a line one pixel wide is broken by its style.</summary>
    public SKPaint Paint() => new()
    {
        Color = Color, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1, Width), IsAntialias = false,
        PathEffect = Width > 1 ? null : (Style & StyleMask) switch
        {
            Dash => SKPathEffect.CreateDash([18, 6], 0),
            Dot => SKPathEffect.CreateDash([3, 3], 0),
            DashDot => SKPathEffect.CreateDash([9, 6, 3, 6], 0),
            DashDotDot => SKPathEffect.CreateDash([9, 3, 3, 3, 3, 3], 0),
            _ => null,
        },
    };
}

internal sealed class GdiFont(FontDescribed described) : GdiObject
{
    public FontDescribed Described = described;

    public Face Face { get; } = FaceOf(described);

    /// <summary>The lines its words have under them or through them.</summary>
    public void Rule(SKCanvas canvas, float x, int width, int baseline, SKPaint paint)
    {
        using SKPaint line = new() { Color = paint.Color };
        if (Described.Underline != 0)
        {
            canvas.DrawRect(SKRect.Create(x, baseline + 1, width, 1), line);
        }
        if (Described.StrikeOut != 0)
        {
            canvas.DrawRect(SKRect.Create(x, baseline - (Face.Ascent / 3), width, 1), line);
        }
    }

    private static unsafe Face FaceOf(FontDescribed font) => Face.Of(new string(font.Name), font.Height, font.Weight, font.Italic != 0);
}

internal sealed unsafe class GdiBitmap(Surface surface) : GdiObject, IGivenBack
{
    public void GivenBack()
    {
        if (Surface.Leave())
        {
            (SKBitmap? before, SeenThrough) = (SeenThrough, null);
            if (before is not null)
            {
                PixelWeight.Free(before);
            }
        }
    }

    public Surface Surface { get; } = surface;

    /// <summary>The memory its bits lie in for the program to read and write (CreateDIBSection); null elsewhere.</summary>
    public OwnBits? Memory { get; init; }

    public nint Bits => Memory?.At ?? 0;

    /// <summary>The picture it was made of with how solid each of its pixels was, which an image list keeps; null where all were.</summary>
    public SKBitmap? SeenThrough { get; private set; }

    public GdiBitmap Seen(SKBitmap? through)
    {
        SeenThrough = through?.Weighed();
        return this;
    }

    private uint[]? colors;
    private int drawn;

    /// <summary>Its pixels as their bits are, where its surface has them thinned by how solid they are: an icon's (0xAARRGGBB). None once it is drawn on.</summary>
    public uint[]? Colors32 => Surface.Times == drawn ? colors : null;

    public GdiBitmap With(uint[] bits)
    {
        (colors, drawn) = (bits, Surface.Times);
        return this;
    }

    public int BitCount { get; init; } = 32;

    /// <summary>The colors its bits name, where they name any.</summary>
    public uint[] Colors { get; init; } = [];

    public bool IsBottomUp { get; init; }

    /// <summary>The bytes of one of its rows as its description gives them.</summary>
    public int Stride => Bits == 0 ? ((Surface.Width * BitCount) + 15) / 16 * 2 : Dib.StrideOf(Surface.Width, BitCount);

    /// <summary>How many of its rows were read from its bits, which a test holds to those that were drawn.</summary>
    internal long RowsRead { get; private set; }

    /// <summary>Its pixels read from its bits, which the program may have written, or those of the rows from one on up to another: only those of 32 bits are its surface's own.</summary>
    public void Read(int from = 0, int to = int.MaxValue)
    {
        if (Bits != 0 && BitCount != 32)
        {
            RowsRead += Math.Max(0, Math.Min(to, Surface.Height) - Math.Max(0, from));
            fixed (uint* colors = Colors)
            {
                Dib.Read(Surface.Bitmap, (byte*)Bits, BitCount, colors, IsBottomUp, from, to);
            }
        }
    }
}

internal sealed class GdiRegion(SKRegion region) : GdiObject
{
    public const int Error = 0, Null = 1, Simple = 2, Complex = 3;

    public SKRegion Region { get; set; } = region;

    public static int KindOf(SKRegion region) => region.IsEmpty ? Null : region.IsRect ? Simple : Complex;
}

/// <summary>A palette, which a screen of true colors takes and leaves.</summary>
internal sealed class GdiPalette : GdiObject;
