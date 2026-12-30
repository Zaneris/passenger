using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Pixels a device context or a Graphics draws on, measured in units of 96 an inch, so many pixels to each; or a page (<see cref="Page"/>), which keeps
/// none: what is drawn goes to a canvas of somebody's, in the page's own dots.</summary>
internal sealed class Surface : IDisposable
{
    private SKSurface shown;
    private bool isDisposed;

    /// <summary>The canvas of a page and how large that is; none for pixels.</summary>
    private (SKCanvas Canvas, int Width, int Height)? page;

    public Surface(SKBitmap bitmap, float scale = 1, bool opaque = false)
    {
        Bitmap = bitmap;
        Scale = scale;
        IsOpaque = opaque;
        shown = Over(bitmap);
        Canvas.Scale(scale);
    }

    /// <summary>A surface over a bitmap's own pixels, its text's edges in the stripes of a screen whose are red, green and blue from
    /// the left.</summary>
    private static SKSurface Over(SKBitmap bitmap) => SKSurface.Create(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal)) ?? throw new InvalidOperationException($"no surface of {bitmap.Info.Width} by {bitmap.Info.Height} pixels");

    public static Surface Of(int width, int height, float scale, bool opaque)
    {
        SKImageInfo pixels = new(Math.Max(1, (int)MathF.Ceiling(width * scale)), Math.Max(1, (int)MathF.Ceiling(height * scale)), SKColorType.Bgra8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        return new Surface(new SKBitmap(pixels), scale, opaque);
    }

    public SKBitmap Bitmap { get; private set; }

    /// <summary>What draws on it: whoever takes it is taken to.</summary>
    public SKCanvas Canvas
    {
        get
        {
            IsDrawnOn = true;
            return page?.Canvas ?? shown.Canvas;
        }
    }

    /// <summary>Whether it was drawn on since someone last said it was not.</summary>
    public bool IsDrawnOn { get; set; }

    /// <summary>Whether the caret on it has gone on or off since it was shown.</summary>
    public bool HasBlinked { get; set; }

    public float Scale { get; private set; }

    public int Width => page?.Width ?? (int)(Bitmap.Width / Scale);

    public int Height => page?.Height ?? (int)(Bitmap.Height / Scale);

    /// <summary>A page so large, on nothing yet.</summary>
    public static Surface Page(int width, int height)
    {
        Surface surface = Of(1, 1, 1, opaque: false);
        surface.Turn(null, width, height);
        return surface;
    }

    /// <summary>Has what is drawn on a page from here on go to another canvas, one that records it maybe, or nowhere.</summary>
    public void Turn(SKCanvas? canvas, int width, int height, Recording? records = null) => (page, Recording) = ((canvas ?? new SKNoDrawCanvas(width, height), width, height), records);

    /// <summary>What keeps the steps of all that is drawn on it, to be drawn at any size.</summary>
    public Recording? Recording { get; private set; }

    /// <summary>Its pixels as a program reads and writes them, one to each of its units: one drawn finer is drawn so from here on.</summary>
    public SKBitmap Plain
    {
        get
        {
            if (Scale != 1)
            {
                (SKBitmap fine, SKSurface surface, SKRect whole) = (Bitmap, shown, SKRect.Create(Width, Height));
                Bitmap = new SKBitmap(fine.Info.WithSize(Width, Height));
                Scale = 1;
                shown = Over(Bitmap);
                using (SKImage drawn = SKImage.FromBitmap(fine))
                {
                    Canvas.DrawImage(drawn, whole, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
                }
                surface.Dispose();
                fine.Dispose();
            }
            return Bitmap;
        }
    }

    /// <summary>Whether its pixels are shown as they are, with nothing under them.</summary>
    public bool IsOpaque { get; }

    /// <summary>Whether its first row in memory is its lowest (a DIB of a positive height): drawn turned over, so a reader of its
    /// bits finds them so.</summary>
    public bool IsBottomUp { get; private init; }

    /// <summary>Pixels in memory of the program's own, 32 bits each.</summary>
    public static Surface Over(nint memory, int width, int height, int stride, bool bottomUp)
    {
        SKBitmap bitmap = new();
        bitmap.InstallPixels(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque), memory, stride);
        Surface surface = new(bitmap, opaque: true) { IsBottomUp = bottomUp };
        if (bottomUp)
        {
            surface.Canvas.Translate(0, height);
            surface.Canvas.Scale(1, -1);
        }
        return surface;
    }

    /// <summary>Takes another size, what was drawn kept in its corner: what holds it draws on from there.</summary>
    public void Resize(int width, int height)
    {
        (SKBitmap before, SKSurface surface) = (Bitmap, shown);
        Bitmap = new SKBitmap(before.Info.WithSize((int)MathF.Ceiling(width * Scale), (int)MathF.Ceiling(height * Scale)));
        shown = Over(Bitmap);
        using (SKImage kept = SKImage.FromBitmap(before))
        {
            Canvas.DrawImage(kept, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        }
        Canvas.Scale(Scale);
        surface.Dispose();
        before.Dispose();
    }

    /// <summary>A picture's pixels drawn each on one of its units.</summary>
    public void Lay(SKBitmap picture, float x, float y)
    {
        using SKImage image = SKImage.FromBitmap(picture);
        Canvas.DrawImage(image, x, y, new SKSamplingOptions(SKFilterMode.Nearest));
    }

    /// <summary>Draws from an origin, within a region in the surface's units where one is given; nothing once it is gone with its
    /// window.</summary>
    public void Draw(SKRegion? clip, float x, float y, Action<SKCanvas> draw)
    {
        if (isDisposed)
        {
            return;
        }
        int saved = Canvas.Save();
        bool before = Glyphs.OnPage(page is not null);
        try
        {
            if (clip is not null)
            {
                // Skia clips to a region's own pixels whatever the canvas is turned or scaled by, so elsewhere its outline clips.
                if (Canvas.TotalMatrix.IsIdentity)
                {
                    Canvas.ClipRegion(clip);
                }
                else
                {
                    using SKPath outline = clip.GetBoundaryPath() ?? new SKPath();
                    Canvas.ClipPath(outline);
                }
            }
            Canvas.Translate(x, y);
            draw(Canvas);
        }
        finally
        {
            // One drawing that fails leaves its clip to no other, or the window would show nothing more until it is sized.
            Canvas.RestoreToCount(saved);
            Glyphs.OnPage(before);
        }
    }

    public void Dispose()
    {
        isDisposed = true;
        shown.Dispose();
        Bitmap.Dispose();
    }
}
