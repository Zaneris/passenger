using System.Collections.Concurrent;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Glyphs drawn as Windows draws them, the same on every system: each one's outline fitted to whole rows at its baseline,
/// its small letters' height and its capitals', its edges in a screen's red, green and blue stripes where its pixels are shown as
/// they are, and GDI's, whose fonts ask to be hinted, as heavy as its hinting leaves a stem, which GDI+'s does not.</summary>
internal static class Glyphs
{
    /// <summary>How finely a pixel is measured across, how many of those a stripe takes its light from, and the stripes a pixel has.</summary>
    private const int Fine = 6, Stripes = 3;

    /// <summary>The scale from which a screen is too fine to show a stripe's color.</summary>
    private const float Sharp = 1.5f;

    /// <summary>How much wider than its outline a stem is as hinted, and the size from which it grows with the glyph.</summary>
    private const float Wider = 0.15f, WideFrom = 24;

    private static readonly ConcurrentDictionary<Key, Mask> Made = new();

    /// <summary>Whether what this thread draws on now is a page (<see cref="Surface.Page"/>), which keeps glyphs as letters, for whoever shows it to draw at any size.</summary>
    [ThreadStatic]
    private static bool isOnPage;

    /// <summary>Has this thread's glyphs be a page's letters, or a screen's again; how it was before.</summary>
    public static bool OnPage(bool page)
    {
        bool before = isOnPage;
        isOnPage = page;
        return before;
    }

    private readonly record struct Key(nint Typeface, float Size, bool Bold, float Skew, bool Hinted, ushort Glyph, int Phase, bool Striped);

    /// <summary>A glyph's coverage round its origin, one byte for each stripe or each pixel.</summary>
    private sealed record Mask(int Left, int Top, int Width, int Height, byte[] Coverage);

    /// <summary>Glyphs at their places, their edges as asked. The font is every drawing's of its size, on whichever thread, so it is only read.</summary>
    public static void Draw(SKCanvas canvas, SKFont font, ReadOnlySpan<ushort> glyphs, ReadOnlySpan<SKPoint> places, SKPaint paint, SKFontEdging edging)
    {
        SKMatrix matrix = canvas.TotalMatrix;
        if (glyphs.IsEmpty)
        {
            return;
        }
        if (isOnPage)
        {
            using SKFont letters = new(font.Typeface, font.Size, font.ScaleX, font.SkewX) { Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None, Subpixel = true, Embolden = font.Embolden };
            Put(canvas, letters, glyphs, places, paint);
            return;
        }
        if (edging == SKFontEdging.Alias || matrix.SkewX != 0 || matrix.SkewY != 0 || matrix.ScaleX <= 0 || matrix.ScaleX != matrix.ScaleY)
        {
            DrawOutlines(canvas, font, glyphs, places, paint, edging);
            return;
        }
        bool striped = edging == SKFontEdging.SubpixelAntialias && matrix.ScaleX < Sharp;
        (Mask Mask, int X, int Y)[] run = new (Mask, int, int)[glyphs.Length];
        SKRectI area = SKRectI.Empty;
        for (int i = 0; i < glyphs.Length; i++)
        {
            SKPoint at = matrix.MapPoint(places[i]);
            int fine = (int)MathF.Round(at.X * Fine);
            int x = (int)MathF.Floor(fine / (float)Fine);
            Mask mask = MaskOf(font, matrix.ScaleX, glyphs[i], fine - (x * Fine), striped);
            run[i] = (mask, x + mask.Left, (int)MathF.Round(at.Y) + mask.Top);
            SKRectI bounds = SKRectI.Create(run[i].X, run[i].Y, mask.Width, mask.Height);
            area = area.IsEmpty ? bounds : bounds.IsEmpty ? area : SKRectI.Union(area, bounds);
        }
        area.Intersect(canvas.DeviceClipBounds);
        if (area is not { Width: > 0, Height: > 0 })
        {
            // Beside what may be drawn in, or only at its edge, which leaves an area of no width that is not called empty.
            return;
        }
        int each = striped ? Stripes : 1;
        byte[] coverage = new byte[area.Width * area.Height * each];
        foreach ((Mask mask, int x, int y) in run)
        {
            Lay(mask, x - area.Left, y - area.Top, coverage, area.Width, area.Height, each);
        }
        Weigh(coverage, paint.Color);
        canvas.Save();
        canvas.ResetMatrix();
        if (striped)
        {
            PutStriped(canvas, coverage, area, paint.Color);
        }
        else
        {
            PutPlain(canvas, coverage, area, paint);
        }
        canvas.Restore();
    }

    private static void Lay(Mask mask, int x, int y, byte[] into, int width, int height, int each)
    {
        for (int row = Math.Max(0, -y); row < mask.Height && y + row < height; row++)
        {
            int from = Math.Max(0, -x);
            int count = Math.Min(mask.Width, width - x) - from;
            for (int i = 0; i < count * each; i++)
            {
                ref byte held = ref into[((((y + row) * width) + x + from) * each) + i];
                held = (byte)Math.Min(byte.MaxValue, held + mask.Coverage[(((row * mask.Width) + from) * each) + i]);
            }
        }
    }

    /// <summary>The coverage as it is seen: dark words on a light ground a little lighter between none and all, light ones a little
    /// heavier, as ClearType mixes the two at a gamma of its own.</summary>
    private static void Weigh(byte[] coverage, SKColor color)
    {
        const float Inverse = 0.823f, Red = 0.299f, Green = 0.587f, Blue = 0.114f;
        float light = ((color.Red * Red) + (color.Green * Green) + (color.Blue * Blue)) / byte.MaxValue;
        Span<byte> weighed = stackalloc byte[byte.MaxValue + 1];
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            float covered = i / (float)byte.MaxValue;
            float dark = 1 - MathF.Pow(1 - covered, Inverse);
            float bright = MathF.Pow(covered, Inverse);
            weighed[i] = (byte)MathF.Round(((dark * (1 - light)) + (bright * light)) * color.Alpha);
        }
        for (int i = 0; i < coverage.Length; i++)
        {
            coverage[i] = weighed[coverage[i]];
        }
    }

    /// <summary>Lays a color on what is there, as much of it in each stripe as is covered there: what is there dimmed by that much,
    /// then the color's own light added.</summary>
    private static void PutStriped(SKCanvas canvas, byte[] coverage, SKRectI area, SKColor color)
    {
        SKImageInfo info = new(area.Width, area.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        byte[] kept = new byte[info.BytesSize];
        byte[] added = new byte[info.BytesSize];
        for (int i = 0; i < area.Width * area.Height; i++)
        {
            (byte red, byte green, byte blue) = (coverage[i * Stripes], coverage[(i * Stripes) + 1], coverage[(i * Stripes) + 2]);
            Set(kept, i, byte.MaxValue - blue, byte.MaxValue - green, byte.MaxValue - red);
            Set(added, i, color.Blue * blue / byte.MaxValue, color.Green * green / byte.MaxValue, color.Red * red / byte.MaxValue);
        }
        Put(canvas, kept, info, area, SKBlendMode.Multiply);
        if (color.Red + color.Green + color.Blue > 0)
        {
            Put(canvas, added, info, area, SKBlendMode.Plus);
        }

        static void Set(byte[] pixels, int at, int blue, int green, int red) =>
            (pixels[at * 4], pixels[(at * 4) + 1], pixels[(at * 4) + 2], pixels[(at * 4) + 3]) = ((byte)blue, (byte)green, (byte)red, byte.MaxValue);
    }

    private static void Put(SKCanvas canvas, byte[] pixels, SKImageInfo info, SKRectI area, SKBlendMode mode)
    {
        using SKImage image = SKImage.FromPixelCopy(info, pixels, info.RowBytes);
        using SKPaint paint = new() { BlendMode = mode };
        canvas.DrawImage(image, area.Left, area.Top, new SKSamplingOptions(SKFilterMode.Nearest), paint);
    }

    private static void PutPlain(SKCanvas canvas, byte[] coverage, SKRectI area, SKPaint paint)
    {
        SKImageInfo info = new(area.Width, area.Height, SKColorType.Alpha8, SKAlphaType.Premul);
        using SKImage image = SKImage.FromPixelCopy(info, coverage, info.RowBytes);
        using SKPaint inked = paint.Clone();
        inked.Color = paint.Color.WithAlpha(byte.MaxValue);
        canvas.DrawImage(image, area.Left, area.Top, new SKSamplingOptions(SKFilterMode.Nearest), inked);
    }

    /// <summary>Glyphs a canvas turns, as their own outlines, as heavy as the others; those of one bit a pixel as the system has them.</summary>
    private static void DrawOutlines(SKCanvas canvas, SKFont font, ReadOnlySpan<ushort> glyphs, ReadOnlySpan<SKPoint> places, SKPaint paint, SKFontEdging edging)
    {
        if (edging != SKFontEdging.Alias)
        {
            using SKPaint wider = paint.Clone();
            (wider.Style, wider.StrokeWidth, wider.IsAntialias) = (font.Hinting == SKFontHinting.None ? SKPaintStyle.Fill : SKPaintStyle.StrokeAndFill, Wider * Math.Max(1, font.Size / WideFrom), true);
            for (int i = 0; i < glyphs.Length; i++)
            {
                using SKPath? outline = font.GetGlyphPath(glyphs[i]);
                if (outline is not null)
                {
                    canvas.Save();
                    canvas.Translate(places[i]);
                    canvas.DrawPath(outline, wider);
                    canvas.Restore();
                }
            }
            return;
        }
        using SKFont plain = new(font.Typeface, font.Size, font.ScaleX, font.SkewX) { Edging = edging, Hinting = font.Hinting, Subpixel = font.Subpixel, Embolden = font.Embolden };
        Put(canvas, plain, glyphs, places, paint);
    }

    private static void Put(SKCanvas canvas, SKFont font, ReadOnlySpan<ushort> glyphs, ReadOnlySpan<SKPoint> places, SKPaint paint)
    {
        using SKTextBlobBuilder builder = new();
        builder.AddPositionedRun(glyphs, font, places);
        using SKTextBlob? blob = builder.Build();
        if (blob is not null)
        {
            canvas.DrawText(blob, 0, 0, paint);
        }
    }

    private static Mask MaskOf(SKFont font, float scale, ushort glyph, int phase, bool striped) =>
        Made.GetOrAdd(new Key(font.Typeface.Handle, font.Size * scale, font.Embolden, font.SkewX, font.Hinting != SKFontHinting.None, glyph, phase, striped), static (key, held) => Cover(held, key), font);

    private static Mask Cover(SKFont font, Key key)
    {
        using SKFont sized = new(font.Typeface, key.Size) { Embolden = key.Bold, SkewX = key.Skew, Hinting = SKFontHinting.None, Subpixel = true };
        using SKPath? outline = sized.GetGlyphPath(key.Glyph);
        if (outline is null || outline.IsEmpty)
        {
            return new Mask(0, 0, 0, 0, []);
        }
        using SKPath fitted = Fitted(outline, sized.Metrics);
        // A pixel more at each side: a stripe takes light from beside its own pixel.
        SKRect bounds = fitted.Bounds;
        (int left, int top) = ((int)MathF.Floor(bounds.Left) - 1, (int)MathF.Floor(bounds.Top) - 1);
        (int width, int height) = ((int)MathF.Ceiling(bounds.Right) + 3 - left, (int)MathF.Ceiling(bounds.Bottom) + 1 - top);
        SKImageInfo info = new(width * Fine, height, SKColorType.Alpha8, SKAlphaType.Premul);
        byte[] fine = new byte[info.BytesSize];
        using (SKSurface surface = SKSurface.Create(info))
        {
            using SKPaint paint = new() { IsAntialias = true, Style = key.Hinted ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Fill, StrokeWidth = Wider * Math.Max(1, key.Size / WideFrom), Color = SKColors.White };
            surface.Canvas.Scale(Fine, 1);
            surface.Canvas.Translate((key.Phase / (float)Fine) - left, -top);
            surface.Canvas.DrawPath(fitted, paint);
            using SKPixmap pixels = surface.PeekPixels();
            for (int y = 0; y < height; y++)
            {
                pixels.GetPixelSpan<byte>().Slice(y * pixels.RowBytes, info.Width).CopyTo(fine.AsSpan(y * info.Width));
            }
        }
        int each = key.Striped ? Stripes : 1;
        byte[] coverage = new byte[width * height * each];
        for (int i = 0; i < coverage.Length; i++)
        {
            (int pixel, int stripe) = (i % (width * each) / each, i % each);
            int from = (pixel * Fine) + (key.Striped ? (stripe - 1) * (Fine / Stripes) : 0);
            int sum = 0;
            for (int x = Math.Max(0, from); x < Math.Min(info.Width, from + Fine); x++)
            {
                sum += fine[(i / (width * each) * info.Width) + x];
            }
            coverage[i] = (byte)(sum / Fine);
        }
        return new Mask(left, top, width, height, coverage);
    }

    /// <summary>An outline with its small letters' tops and its capitals' on whole rows, and what passes those lines and the
    /// baseline by a hair (a round letter's) brought back to them.</summary>
    private static SKPath Fitted(SKPath outline, SKFontMetrics metrics)
    {
        const float Hair = 0.025f, Capitals = 0.6f;
        float hair = Hair * (metrics.Descent - metrics.Ascent);
        (float small, float capital) = (metrics.XHeight, metrics.CapHeight);
        if (small <= 0 || capital <= small)
        {
            return new SKPath(outline);
        }
        (float smallFitted, float capitalFitted) = (Math.Max(1, MathF.Round(small)), Math.Max(2, MathF.Floor(capital + Capitals)));
        using SKPathBuilder made = new() { FillType = outline.FillType };
        using SKPath.RawIterator verbs = outline.CreateRawIterator();
        Span<SKPoint> at = stackalloc SKPoint[4];
        while (verbs.Next(at) is var verb && verb != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    made.MoveTo(Fit(at[0]));
                    break;
                case SKPathVerb.Line:
                    made.LineTo(Fit(at[1]));
                    break;
                case SKPathVerb.Quad:
                    made.QuadTo(Fit(at[1]), Fit(at[2]));
                    break;
                case SKPathVerb.Conic:
                    made.ConicTo(Fit(at[1]), Fit(at[2]), verbs.ConicWeight());
                    break;
                case SKPathVerb.Cubic:
                    made.CubicTo(Fit(at[1]), Fit(at[2]), Fit(at[3]));
                    break;
                case SKPathVerb.Close:
                    made.Close();
                    break;
            }
        }
        return made.Detach();

        SKPoint Fit(SKPoint point)
        {
            float up = -point.Y;
            float fitted = up < -hair ? up
                : up <= 0 ? 0
                : up <= small ? up * smallFitted / small
                : up <= small + hair ? smallFitted
                : up <= capital ? smallFitted + ((up - small) * (capitalFitted - smallFitted) / (capital - small))
                : up <= capital + hair ? capitalFitted : up - capital + capitalFitted;
            return new SKPoint(point.X, -fitted);
        }
    }
}
