using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The pixel formats a picture's bits are handed over in (PixelFormat).</summary>
internal static class PixelFormat
{
    public const int Rgb24 = 137224, Rgb32 = 139273, Argb32 = 2498570, PremultipliedArgb32 = 925707, Indexed1 = 196865, Indexed4 = 197634, Indexed8 = 198659, Gray16 = 1052676, Rgb555 = 135173,
        Rgb565 = 135174, Argb1555 = 397319, Rgb48 = 1060876, Argb64 = 3424269, PremultipliedArgb64 = 1851406;

    private const int BitsShift = 8, BitsMask = 0xFF;

    public static int BitsOf(int format) => (format >> BitsShift) & BitsMask;

    public static bool IsOpaque(int format) => format is Rgb24 or Rgb32 or Rgb555 or Rgb565 or Rgb48 or Gray16 || IsIndexed(format);

    public static bool IsIndexed(int format) => format is Indexed1 or Indexed4 or Indexed8;

    /// <summary>Whether a picture may have it. One of grays can be made, and then nothing done with it, as on Windows.</summary>
    public static bool IsOne(int format) => IsRead(format) || format == Gray16;

    public static bool IsRead(int format) => format is Argb32 or PremultipliedArgb32 or Argb1555 or Argb64 or PremultipliedArgb64 || (IsOpaque(format) && format != Gray16);

    /// <summary>Whether a Graphics is made of one.</summary>
    public static bool IsDrawnOn(int format) => IsRead(format) && !IsIndexed(format) && format != Argb1555;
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

/// <summary>A picture: its pixels in its own format, as a program reads and writes them, and the surface it is drawn on and from, which has each color thinned by how solid it is. Either is made once
/// it is asked for, and takes what the other has newer.</summary>
internal sealed unsafe class GpImage : IGivenBack
{
    private Surface? surface;
    private PictureRows? rows;

    /// <summary>What the program's own memory held as the surface was last made of it; null where the rows are the picture's.</summary>
    private PictureRows? seen;

    /// <summary>Whether the rows have what the surface hasn't, and how often that was drawn on as it was last the same as they.</summary>
    private bool isWritten;
    private int drawn;

    public GpImage(Surface surface) => (this.surface, Width, Height) = (surface, surface.Width, surface.Height);

    /// <param name="rows">The picture's own from here on.</param>
    public GpImage(PictureRows rows) => (this.rows, isWritten, Width, Height, Format) = (rows, true, rows.Width, rows.Height, rows.Format);

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Whether it was made of a bitmap of GDI's, which its flags say.</summary>
    public bool IsOfGdi { get; init; }

    public void GivenBack()
    {
        if (surface?.IsOfThisThread != false)
        {
            // What was drawn by one that is out still goes to the program's memory, but from no finalizer: the program may have let go of that.
            TakeDrawn();
            rows?.Free();
            seen?.Free();
        }
        (rows, seen) = (null, null);
        surface?.Leave();
    }

    /// <summary>What it is drawn on and from, with all that was written into its rows.</summary>
    public Surface Surface
    {
        get
        {
            isLooked = false;
            return Current();
        }
    }

    /// <summary>Has the surface show what was written into the rows, for a Graphics that draws on it. The program's memory is looked at once for all that is drawn in a row: each look goes over
    /// the whole of it.</summary>
    public void Refresh()
    {
        if (!isLooked || isWritten)
        {
            Current();
            isLooked = true;
        }
    }

    private bool isLooked;

    private Surface Current()
    {
        if (surface is null)
        {
            surface = Surface.Of(Width, Height, 1, PixelFormat.IsOpaque(Format));
            drawn = surface.Times;
        }
        if (rows is { } held && (isWritten || (held.IsPrograms && HasProgramWritten(held))))
        {
            TakeDrawn();
            Show(surface, held);
            (isWritten, drawn) = (false, surface.Times);
        }
        return surface;
    }

    /// <summary>Its pixels in its own format, with all that was drawn.</summary>
    public PictureRows Rows
    {
        get
        {
            isLooked = false;
            bool isNew = rows is null;
            rows ??= new PictureRows(Width, Height, Format);
            TakeDrawn(whole: isNew);
            return rows;
        }
    }

    private bool HasProgramWritten(PictureRows held)
    {
        int length = ((Width * PixelFormat.BitsOf(Format)) + 7) / 8;
        for (int y = 0; seen is not null && y < Height; y++)
        {
            if (!new ReadOnlySpan<byte>(held.Row(y), length).SequenceEqual(new ReadOnlySpan<byte>(seen.Row(y), length)))
            {
                return true;
            }
        }
        return seen is null;
    }

    /// <summary>One pixel, by that alone: what was drawn is brought into the rows for more than one.</summary>
    public uint At(int x, int y)
    {
        uint exact = 0;
        rows?.Colors(x, y, new Span<uint>(ref exact));
        if (surface is null || isWritten || (rows is not null && surface.Times == drawn))
        {
            return rows is null ? Shown() : exact;
        }
        return rows is not null && Thin(seen is null ? exact : SeenAt()) == *(uint*)surface.Plain.GetAddress(x, y) ? exact : Shown();

        uint Shown() => (uint)Surface.Plain.GetPixel(x, y) | (PixelFormat.IsOpaque(Format) ? 0xFF000000 : 0);

        uint SeenAt()
        {
            uint had = 0;
            seen!.Colors(x, y, new Span<uint>(ref had));
            return had;
        }

        uint Thin(uint color)
        {
            using SKBitmap one = new(new SKImageInfo(1, 1, SKColorType.Bgra8888, surface.Plain.AlphaType));
            PixelRows.Set(one, 0, 0, new SKColor(color));
            return *(uint*)one.GetPixels();
        }
    }

    /// <summary>Gives one pixel a color on both sides, so that neither is made anew for it.</summary>
    public void Set(int x, int y, uint color)
    {
        const uint Solid = 0xFF000000;
        if (rows is null && (color < Solid || Format is not (PixelFormat.Argb32 or PixelFormat.PremultipliedArgb32 or PixelFormat.Rgb32 or PixelFormat.Rgb24)))
        {
            _ = Rows;
        }
        rows?.Set(x, y, [color]);
        if (surface is null || isWritten)
        {
            return;
        }
        rows?.Colors(x, y, new Span<uint>(ref color));
        PixelRows.Set(surface.Plain, x, y, new SKColor(color));
        seen?.Set(x, y, [color]);
    }

    /// <summary>A program wrote into its rows, over whatever was drawn meanwhile.</summary>
    public void Written() => (isWritten, drawn) = (true, surface?.Times ?? 0);

    /// <summary>Whether its rows say more than its surface, which has no color for a pixel that shows nothing and a rough one for one that hardly does.</summary>
    public bool HasRows => rows is not null;

    /// <summary>It was cleared: there is nothing in its rows any more that the surface doesn't say.</summary>
    public void Cleared()
    {
        if (rows is { IsPrograms: true })
        {
            TakeDrawn(whole: true);
        }
        else if (rows is not null && Locked is null)
        {
            rows.Free();
            (rows, isWritten) = (null, false);
        }
    }

    /// <summary>What Skia calls the picture's format, where it has the same: it takes a whole picture at once.</summary>
    private SKAlphaType? SkiasOwn => Format switch
    {
        PixelFormat.Argb32 => SKAlphaType.Unpremul, PixelFormat.PremultipliedArgb32 => SKAlphaType.Premul, PixelFormat.Rgb32 => SKAlphaType.Opaque, _ => null,
    };

    /// <summary>Puts the rows on the surface; of the program's memory those alone that changed there.</summary>
    private void Show(Surface on, PictureRows held)
    {
        SKBitmap plain = on.Plain;
        bool isWhole = isWritten || seen is null;
        if (held.IsPrograms)
        {
            seen ??= new PictureRows(Width, Height, Format);
        }
        if (!held.IsPrograms && SkiasOwn is { } own)
        {
            PixelRows.Take(plain, new SKRectI(0, 0, Width, Height), sizeof(uint), own, held.Scan, held.Stride);
            return;
        }
        int length = ((Width * PixelFormat.BitsOf(Format)) + 7) / 8;
        uint[] line = new uint[Width];
        fixed (uint* given = line)
        {
            for (int y = 0; y < Height; y++)
            {
                ReadOnlySpan<byte> now = new(held.Row(y), length);
                if (held.IsPrograms)
                {
                    Span<byte> before = new(seen!.Row(y), length);
                    if (!isWhole && now.SequenceEqual(before))
                    {
                        continue;
                    }
                    now.CopyTo(before);
                }
                held.Colors(0, y, line);
                PixelRows.Take(plain, SKRectI.Create(0, y, Width, 1), sizeof(uint), SKAlphaType.Unpremul, (byte*)given, Width * sizeof(uint));
            }
        }
    }

    /// <summary>Puts what was drawn into the program's memory, where the picture lies in that: the program looks there next, and asks nobody.</summary>
    public void HandOver()
    {
        if (rows is { IsPrograms: true })
        {
            TakeDrawn();
            isLooked = false;
        }
    }

    /// <summary>Takes into the rows what was drawn since: a pixel whose color the surface still has as it was made of it stays as exact as it is, or as the program has written it since.</summary>
    private void TakeDrawn(bool whole = false)
    {
        if (surface is not { IsGone: false } on || rows is not { } held || (!whole && on.Times == drawn))
        {
            return;
        }
        SKBitmap plain = on.Plain;
        if (whole && SkiasOwn is { } own && !held.IsPrograms)
        {
            PixelRows.Give(plain, new SKRectI(0, 0, Width, Height), sizeof(uint), own, held.Scan, held.Stride);
            drawn = on.Times;
            return;
        }
        using SKBitmap thin = new(new SKImageInfo(Width, 1, SKColorType.Bgra8888, plain.AlphaType));
        (uint[] now, uint[] had) = (new uint[Width], new uint[Width]);
        ReadOnlySpan<uint> made = new((void*)thin.GetPixels(), Width);
        fixed (uint* before = had)
        {
            for (int y = 0; y < Height; y++)
            {
                ReadOnlySpan<uint> shown = new((void*)plain.GetAddress(0, y), Width);
                if (!whole)
                {
                    (seen ?? held).Colors(0, y, had);
                    PixelRows.Take(thin, SKRectI.Create(0, 0, Width, 1), sizeof(uint), SKAlphaType.Unpremul, (byte*)before, Width * sizeof(uint));
                    if (made.SequenceEqual(shown))
                    {
                        continue;
                    }
                }
                PixelRows.Part(plain, 0, y, Width, 1).CopyTo(now, 0);
                for (int x = 0; x < Width; x++)
                {
                    int from = x;
                    while (x < Width && (whole || made[x] != shown[x]))
                    {
                        x++;
                    }
                    if (x > from)
                    {
                        held.Set(from, y, now.AsSpan(from, x - from));
                        seen?.Set(from, y, now.AsSpan(from, x - from));
                    }
                }
            }
        }
        drawn = on.Times;
    }

    /// <summary>Turns it by quarters, and then mirrors it across.</summary>
    public void Turn(int quarters, bool mirrored)
    {
        if (rows is null)
        {
            Surface before = Surface;
            surface = new Surface(PixelRows.Turned(before.Plain, quarters, mirrored), opaque: before.IsOpaque);
            before.Leave();
            drawn = surface.Times;
        }
        else
        {
            PictureRows before = Rows;
            rows = before.Turned(quarters, mirrored);
            surface?.Leave();
            before.Free();
            seen?.Free();
            (surface, seen, isWritten, drawn) = (null, null, true, 0);
        }
        (Width, Height) = quarters % 2 == 0 ? (Width, Height) : (Height, Width);
        // Turned it is a picture of the program's, with one frame.
        (Moving, isOfProgram) = (null, isOfProgram || Moving is not null);
    }

    /// <summary>The frames of one that moves, of which it shows one; null for a picture that stands still, or is turned.</summary>
    public GifFrames? Moving { get; private set; }

    /// <summary>What its file says of it beside its pixels.</summary>
    public PictureProperty[] Properties { get => isOfProgram ? [] : properties; init => properties = value; }

    private readonly PictureProperty[] properties = [];

    /// <summary>One of a file that moves, showing its first frame.</summary>
    public static GpImage Of(GifFrames frames)
    {
        GpImage made = new(new PictureRows(frames.Width, frames.Height, PixelFormat.Argb32)) { File = FileFormat.Gif, Properties = frames.Properties, Moving = frames };
        made.Show(0);
        return made;
    }

    /// <summary>Shows another of its frames in place of this one, with whatever was drawn or written into that gone.</summary>
    public void Show(int frame)
    {
        ReadOnlySpan<uint> colors = Moving!.Show(frame);
        PictureRows held = Rows;
        for (int y = 0; y < Height; y++)
        {
            held.Set(0, y, colors.Slice(y * Width, Width));
        }
        Written();
    }

    public int Format { get; init; } = PixelFormat.Argb32;
    public float DpiX { get; set; } = GpGraphics.ScreenDots;
    public float DpiY { get; set; } = GpGraphics.ScreenDots;

    /// <summary>The printer whose page it is a picture of, where it is drawn rather than painted (a metafile).</summary>
    public PrintJob? Page { get; init; }

    private Recording? recorded;

    /// <summary>Whether it is steps of drawing, and no pixels.</summary>
    public bool IsDrawn => Page is not null;

    /// <summary>The steps it was drawn with, whole once somebody asks for them; null for a painted one.</summary>
    public Recording? Recorded
    {
        get
        {
            if (recorded?.End() == true)
            {
                Surface.Turn(null, Surface.Width, Surface.Height);
            }
            return recorded;
        }
    }

    /// <summary>One so large in a printer's dots, whose steps are recorded from now on.</summary>
    public static GpImage Recording(PrintJob page, int width, int height)
    {
        Recording steps = new();
        Surface surface = Surface.Page(width, height);
        surface.Turn(steps.Begin(width, height), width, height, steps);
        return new GpImage(surface) { recorded = steps, Page = page, DpiX = PrintMode.Dots, DpiY = PrintMode.Dots };
    }

    /// <summary>The file format it was read from.</summary>
    public Guid File { get => isOfProgram ? FileFormat.Memory : file; init => file = value; }

    private readonly Guid file = FileFormat.Memory;
    private bool isOfProgram;

    /// <summary>The part of it whose bits a program holds (LockBits), and whether what it writes there is taken back.</summary>
    /// <remarks>The rows made for it or given by it; null where it has the picture's own.</remarks>
    public (SKRectI Part, bool Writes, PictureRows? Given)? Locked { get; set; }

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
            steps.Play(canvas);
            return drawn;
        }
    }

    public GpImage Clone()
    {
        if (Recorded is { } steps)
        {
            return new GpImage(Surface.Page(Width, Height)) { recorded = steps, Page = Page, DpiX = DpiX, DpiY = DpiY };
        }
        return rows is not null ? new GpImage(Rows.Copy()) { DpiX = DpiX, DpiY = DpiY, File = File, Properties = Properties, Moving = Moving is null ? null : GifFrames.Of(Moving.File) }
            : new GpImage(new Surface(Surface.Bitmap.Copy(), Surface.Scale, Surface.IsOpaque)) { Format = Format, DpiX = DpiX, DpiY = DpiY, File = File, Properties = Properties };
    }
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
        PixelRows.Change(changed, (_, pixels) =>
        {
            for (int x = 0; x < pixels.Length; x++)
            {
                SKColor color = new(pixels[x]);
                pixels[x] = Remapped.TryGetValue(pixels[x], out uint other) ? other : Key is var (low, high) && IsBetween(color, low, high) ? 0 : pixels[x];
            }
        });
        return changed;
    }

    private static bool IsBetween(SKColor color, SKColor low, SKColor high) =>
        color.Red >= low.Red && color.Red <= high.Red && color.Green >= low.Green && color.Green <= high.Green && color.Blue >= low.Blue && color.Blue <= high.Blue;
}
