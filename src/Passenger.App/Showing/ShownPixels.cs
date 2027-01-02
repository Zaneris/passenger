using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Inspector;
using SkiaSharp;

namespace Passenger.App.Showing;

/// <summary>A picture's pixels, read for the colours words are drawn in and cut to the part and size it is told at. Off the
/// window's thread, once copied from the frame drawn there.</summary>
internal sealed class ShownPixels : IDisposable
{
    /// <summary>The fewest pixels a font must be high for a stroke of it to hold its own colour whole, not one mixed with
    /// what is behind it.</summary>
    private const double Readable = 16;

    /// <summary>The least share of a place one colour must fill to be what is behind the words: over a picture or a wash of
    /// colours nothing is said.</summary>
    private const double Behind = 0.3;

    /// <summary>The most pixels a view is drawn in, 96 MB of them: a larger one is drawn at fewer a unit.</summary>
    private const double Most = 24_000_000;

    private readonly SKBitmap bitmap;
    private readonly double scale;

    /// <param name="bitmap">The picture, its own from now.</param>
    /// <param name="scale">Its pixels a unit.</param>
    public ShownPixels(SKBitmap bitmap, double scale)
    {
        this.bitmap = bitmap;
        this.scale = scale;
    }

    /// <summary>The pixels a unit a view of a size is drawn at where it is asked at so many.</summary>
    public static double Fitting(double width, double height, double scale) => Math.Min(scale, Math.Sqrt(Most / Math.Max(1, width * height)));

    public int Width => bitmap.Width;

    public int Height => bitmap.Height;

    /// <summary>A frame's pixels, copied on the window's thread that made it, so all that is read of them is read off it.</summary>
    public static ShownPixels Of(Bitmap frame, double scale)
    {
        PixelSize size = frame.PixelSize;
        SKColorType? type = frame.Format == PixelFormat.Bgra8888 ? SKColorType.Bgra8888 : frame.Format == PixelFormat.Rgba8888 ? SKColorType.Rgba8888 : null;
        if (type is not { } known)
        {
            using MemoryStream png = new();
            frame.Save(png, PngBitmapEncoderOptions.Default);
            return new ShownPixels(SKBitmap.Decode(png.ToArray()), scale);
        }
        SKBitmap copy = new(new SKImageInfo(size.Width, size.Height, known, frame.AlphaFormat == AlphaFormat.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
        frame.CopyPixels(new PixelRect(size), copy.GetPixels(), copy.ByteCount, copy.RowBytes);
        return new ShownPixels(copy, scale);
    }

    /// <summary>Draws it into a place, each of its pixels a square of its own color where that is larger.</summary>
    public void Onto(SKCanvas canvas, SKRect place)
    {
        using SKImage image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, place, new SKSamplingOptions(SKFilterMode.Nearest));
    }

    /// <summary>Paints over the places of what must not be shown.</summary>
    public void Cover(IReadOnlyList<LookBox> places) => AppSecrets.Cover(bitmap, 0, 0, scale, [.. places.Select(p => new Box(p.X, p.Y, p.Width, p.Height))]);

    /// <summary>The colour of the words at a place and of what is behind them: the colour that fills most of it, and of the
    /// rest the one standing out from that the most, as every pixel between the two is a mix of them; that one colour for
    /// both where there is no other, as of words in the colour of their ground. Null where the words are too small to hold a
    /// colour, or no one colour is behind them.</summary>
    public (uint Words, uint Ground)? Inks(LookBox place, double size)
    {
        if (size * scale < Readable)
        {
            return null;
        }
        SKRectI at = SKRectI.Intersect(new SKRectI((int)Math.Floor(place.X * scale), (int)Math.Floor(place.Y * scale), (int)Math.Ceiling(place.Right * scale), (int)Math.Ceiling(place.Bottom * scale)),
            new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (at.Width <= 0 || at.Height <= 0)
        {
            return null;
        }
        Dictionary<uint, int> colours = [];
        // A long text's every row says no more than some of them.
        int step = Math.Max(1, at.Height * at.Width / 400_000);
        int read = 0;
        for (int y = at.Top; y < at.Bottom; y += step)
        {
            for (int x = at.Left; x < at.Right; x++)
            {
                uint colour = (uint)bitmap.GetPixel(x, y);
                colours[colour] = colours.GetValueOrDefault(colour) + 1;
                read++;
            }
        }
        (uint ground, int filled) = colours.MaxBy(c => c.Value);
        if (filled < read * Behind || ground >> 24 < 0xFF)
        {
            return null;
        }
        return colours.Where(c => c.Key != ground && c.Value >= 2).Select(c => ((uint, uint)?)(c.Key, ground)).MaxBy(c => ThemeColours.Ratio(c!.Value.Item1, ground)) ?? (ground, ground);
    }

    /// <summary>The picture, or the part at a place, no side longer than <paramref name="longest"/> pixels, as a PNG with the
    /// pixels a unit it has then and the part it shows.</summary>
    public (byte[] Png, double Scale, LookBox Part) Cut(LookBox? part, int longest)
    {
        SKRectI whole = new(0, 0, bitmap.Width, bitmap.Height);
        SKRectI at = part is null ? whole : SKRectI.Intersect(whole, new SKRectI((int)Math.Floor(part.X * scale), (int)Math.Floor(part.Y * scale), (int)Math.Ceiling(part.Right * scale), (int)Math.Ceiling(part.Bottom * scale)));
        if (at.Width <= 0 || at.Height <= 0)
        {
            at = whole;
        }
        double less = Math.Min(1, (double)longest / Math.Max(at.Width, at.Height));
        using SKBitmap cut = new(Math.Max(1, (int)Math.Round(at.Width * less)), Math.Max(1, (int)Math.Round(at.Height * less)));
        using (SKCanvas canvas = new(cut))
        using (SKImage image = SKImage.FromBitmap(bitmap))
        {
            canvas.DrawImage(image, at, new SKRect(0, 0, cut.Width, cut.Height), new SKSamplingOptions(SKFilterMode.Linear, less < 1 ? SKMipmapMode.Linear : SKMipmapMode.None));
        }
        using SKData png = cut.Encode(SKEncodedImageFormat.Png, 100);
        return (png.ToArray(), scale * less, new LookBox(at.Left / scale, at.Top / scale, at.Width / scale, at.Height / scale));
    }

    public void Dispose() => bitmap.Dispose();
}
