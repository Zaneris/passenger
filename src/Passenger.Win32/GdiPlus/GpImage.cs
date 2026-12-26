using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The pixel formats a picture's bits are handed over in (PixelFormat).</summary>
internal static class PixelFormat
{
    public const int Rgb24 = 137224, Rgb32 = 139273, Argb32 = 2498570, PremultipliedArgb32 = 925707;

    private const int BitsShift = 8, BitsMask = 0xFF;

    public static int BitsOf(int format) => (format >> BitsShift) & BitsMask;

    public static bool IsOpaque(int format) => format is Rgb24 or Rgb32;
}

/// <summary>The file formats a picture may come from or go to (ImageFormat).</summary>
internal static class FileFormat
{
    public static readonly Guid Memory = new("b96b3caa-0728-11d3-9d7b-0000f81ef32e"), Bmp = new("b96b3cab-0728-11d3-9d7b-0000f81ef32e"), Jpeg = new("b96b3cae-0728-11d3-9d7b-0000f81ef32e"),
        Png = new("b96b3caf-0728-11d3-9d7b-0000f81ef32e"), Gif = new("b96b3cb0-0728-11d3-9d7b-0000f81ef32e"), Icon = new("b96b3cb5-0728-11d3-9d7b-0000f81ef32e");

    public static Guid Of(SKEncodedImageFormat format) => format switch
    {
        SKEncodedImageFormat.Png => Png, SKEncodedImageFormat.Jpeg => Jpeg, SKEncodedImageFormat.Gif => Gif, SKEncodedImageFormat.Bmp => Bmp, SKEncodedImageFormat.Ico => Icon, _ => Memory,
    };
}

internal sealed class GpImage(Surface surface)
{
    public Surface Surface { get; set; } = surface;
    public int Format { get; init; } = PixelFormat.Argb32;
    public float DpiX { get; set; } = GpGraphics.ScreenDots;
    public float DpiY { get; set; } = GpGraphics.ScreenDots;

    /// <summary>What records the steps of one that is drawn rather than painted (a metafile), and the printer whose page it is a picture of.</summary>
    public SKPictureRecorder? Recorder { get; private set; }

    public PrintJob? Page { get; init; }

    private SKPicture? recorded;

    /// <summary>Whether it is steps of drawing, and no pixels.</summary>
    public bool IsDrawn => Page is not null;

    /// <summary>The steps it was drawn with, whole once somebody asks for them; null for a painted one.</summary>
    public SKPicture? Recorded
    {
        get
        {
            if (Recorder is { } recorder)
            {
                recorded = recorder.EndRecording();
                Surface.Turn(null, Surface.Width, Surface.Height);
                recorder.Dispose();
                Recorder = null;
            }
            return recorded;
        }
    }

    /// <summary>One so large in a printer's dots, whose steps are recorded from now on.</summary>
    public static GpImage Recording(PrintJob page, int width, int height)
    {
        SKPictureRecorder recorder = new();
        Surface surface = Surface.Page(width, height);
        surface.Turn(recorder.BeginRecording(SKRect.Create(width, height)), width, height);
        return new GpImage(surface) { Recorder = recorder, Page = page, DpiX = PrintMode.Dots, DpiY = PrintMode.Dots };
    }

    /// <summary>The file format it was read from.</summary>
    public Guid File { get; init; } = FileFormat.Memory;

    public int Width => Surface.Width;
    public int Height => Surface.Height;

    /// <summary>The part of it whose bits a program holds (LockBits), and whether what it writes there is taken back.</summary>
    public (SKRectI Part, bool Writes)? Locked { get; set; }

    /// <summary>Its pixels, as whoever keeps it in a file or cuts from it needs: one made of steps has them drawn, on nothing.</summary>
    public SKBitmap Pixels
    {
        get
        {
            if (Recorded is not { } steps)
            {
                return Surface.Bitmap;
            }
            SKBitmap drawn = new(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            using SKCanvas canvas = new(drawn);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawPicture(steps);
            return drawn;
        }
    }

    public GpImage Clone() => Recorded is { } steps ? new(Surface.Page(Width, Height)) { recorded = steps, Page = Page, DpiX = DpiX, DpiY = DpiY } : new(new Surface(Surface.Bitmap.Copy(), Surface.Scale, Surface.IsOpaque)) { Format = Format, DpiX = DpiX, DpiY = DpiY, File = File };
}

/// <summary>How a picture's colors are changed as it is drawn (ImageAttributes).</summary>
internal sealed class GpAttributes
{
    public SKColorFilter? Filter { get; set; }

    /// <summary>How it goes on past its picture (WrapMode); nothing is there where none is asked.</summary>
    public int? WrapMode { get; set; }

    /// <summary>The colors drawn as nothing: each part between two colors' own.</summary>
    public (SKColor Low, SKColor High)? Key { get; set; }

    /// <summary>Colors drawn as others.</summary>
    public Dictionary<uint, uint> Remapped { get; set; } = [];

    /// <summary>A picture as its key and its map of colors leave it; itself where it has neither.</summary>
    public SKBitmap Changed(SKBitmap picture)
    {
        if (Key is null && Remapped.Count == 0)
        {
            return picture;
        }
        SKBitmap changed = picture.Copy();
        for (int y = 0; y < changed.Height; y++)
        {
            for (int x = 0; x < changed.Width; x++)
            {
                SKColor color = changed.GetPixel(x, y);
                if (Remapped.TryGetValue((uint)color, out uint other))
                {
                    changed.SetPixel(x, y, new SKColor(other));
                }
                else if (Key is var (low, high) && color.Red >= low.Red && color.Red <= high.Red && color.Green >= low.Green && color.Green <= high.Green && color.Blue >= low.Blue && color.Blue <= high.Blue)
                {
                    changed.SetPixel(x, y, SKColors.Transparent);
                }
            }
        }
        return changed;
    }
}
