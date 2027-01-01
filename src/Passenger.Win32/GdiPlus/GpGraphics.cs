using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A Graphics: what it draws on, from where, how its units lie, and how it draws.</summary>
internal sealed class GpGraphics : IGivenBack
{
    /// <summary>The dots an inch of a screen, and of a picture that says none.</summary>
    public const float ScreenDots = 96;

    /// <summary>GraphicsUnit's for a screen's dots, or paper's hundredths of an inch.</summary>
    private const int Display = 1;

    private const float HundredthsOfInch = 100;

    private readonly List<(uint Id, GpState State)> saved = [];
    private uint next = 1;

    public GpGraphics(Surface surface, int x, int y, SKRegion? visible)
    {
        (on, X, Y, Visible) = (surface, x, y, visible);
        surface.Hold();
    }

    public void GivenBack()
    {
        // A program that gave its own memory looks there next.
        Picture?.HandOver();
        on.LetGo();
    }

    private readonly Surface on;

    /// <summary>What it draws on, a picture's with what a program wrote into that meanwhile.</summary>
    public Surface Surface
    {
        get
        {
            Picture?.Refresh();
            return on;
        }
    }
    public int X { get; }
    public int Y { get; }

    /// <summary>What its device context lets it draw in, in its own pixels.</summary>
    public SKRegion? Visible { get; }

    /// <summary>The picture it draws on; null for a window or a context.</summary>
    public GpImage? Picture { get; init; }

    /// <summary>The device context it was made of.</summary>
    public nint Context { get; init; }

    /// <summary>The printer whose page it draws on, or a picture of one; null for a screen's or a bitmap's.</summary>
    public PrintJob? Printing { get; init; }

    /// <summary>The dots an inch of what it draws on.</summary>
    public float Dots => Printing is null ? ScreenDots : PrintMode.Dots;

    /// <summary>Whether that context was made for it alone, and goes with it.</summary>
    public bool OwnsContext { get; init; }

    public GpState State { get; private set; } = new();

    public uint Save()
    {
        saved.Add((next, State with { Clip = State.Clip?.Clone() }));
        return next++;
    }

    public void Restore(uint id)
    {
        int at = saved.FindIndex(each => each.Id == id);
        if (at >= 0)
        {
            State = saved[at].State;
            saved.RemoveRange(at, saved.Count - at);
        }
    }

    /// <summary>How many pixels a page's unit is (GraphicsUnit).</summary>
    public float PageUnit => State.PageScale * (Printing is not null && State.PageUnit == Display ? Dots / HundredthsOfInch : UnitPixels(State.PageUnit, Dots));

    /// <summary>A font's em in its page's units: a point is as large whatever those are, and a size in the world's own units (World) is that.</summary>
    public float EmOf(GpFont font) => font.Unit == 0 ? font.Size : font.Pixels(Dots) / PageUnit;

    /// <summary>How many pixels a unit of measure is at so many dots an inch (GraphicsUnit, Unit).</summary>
    public static float UnitPixels(int unit, float dpi)
    {
        const int Point = 3, Inch = 4, Document = 5, Millimeter = 6;
        return unit switch { Point => dpi / 72, Inch => dpi, Document => dpi / 300, Millimeter => dpi / 25.4f, _ => 1 };
    }

    /// <summary>From its world's units to its pixels.</summary>
    public SKMatrix Matrix => State.World.PostConcat(SKMatrix.CreateScale(PageUnit, PageUnit)).PostConcat(State.Outer);

    /// <summary>The same as GDI+ tells it, for which a pixel's middle is where its offset mode says.</summary>
    public SKMatrix Told => State.PixelOffset is GpState.HighOffset or GpState.Half ? Matrix.PostConcat(SKMatrix.CreateTranslation(-0.5f, -0.5f)) : Matrix;

    /// <summary>A container begun: it draws as a new Graphics does, in the units and the clip there are, neither of which the program reaches from inside.</summary>
    /// <param name="units">How its units lie in those there are; null for the same but for the page's, of which it has its own.</param>
    public uint Contain(SKMatrix? units = null)
    {
        GpState inside = new() { Origin = State.Origin, Outer = (units ?? SKMatrix.CreateScale(1 / PageUnit, 1 / PageUnit)).PostConcat(Told), Within = GpRegion.Combined(State.Within, Clip, GpRegion.Intersect) };
        uint state = Save();
        State = inside;
        return state;
    }

    /// <summary>Its clip in its pixels; null for none.</summary>
    public SKRegion? Clip => State.Clip?.Pixels(SKMatrix.Identity);

    /// <summary>What it may draw in, in its pixels: its clip within what its device context lets it.</summary>
    public SKRegion? Drawn => GpRegion.Combined(GpRegion.Combined(Visible, State.Within, GpRegion.Intersect), Clip, GpRegion.Intersect);

    public bool IsSmooth => State.Smoothing is GpState.HighQuality or GpState.Antialiased;

    /// <summary>How much further right and down Skia takes a pixel's middle to lie than GDI+ does: half a pixel, unless its offset
    /// mode says it is there (HighQuality, Half).</summary>
    private float Nudge => State.PixelOffset is 2 or 4 ? 0 : IsSmooth ? 0.5f : 0.49f;

    /// <summary>Draws in its world's units.</summary>
    public void Draw(SKPaint paint, Action<SKCanvas> draw, bool nudged = true)
    {
        paint.IsAntialias = IsSmooth;
        DrawAs(paint, draw, nudged);
    }

    /// <summary>Draws a line, which on a recording is worked out once that is drawn again: how large a pixel is there isn't known before.</summary>
    public void Draw(PenLine line)
    {
        if (Surface.Recording is { } recording)
        {
            (PenLine kept, float nudge) = (line.Kept(), Nudge);
            DrawAt(0, canvas => recording.Late(canvas, (late, scale, fine) =>
            {
                Move(late, kept.IsNudged(scale) ? nudge * fine : 0);
                kept.Draw(late, scale);
            }));
            return;
        }
        SKMatrix matrix = Matrix;
        float scale = MathF.Sqrt(MathF.Abs((matrix.ScaleX * matrix.ScaleY) - (matrix.SkewX * matrix.SkewY)));
        if (ThinLines.IsBetween(Surface) && line.Pixels(matrix, Nudge, scale) is { } pixels)
        {
            using SKRegion? drawn = Drawn;
            using SKRegion? clip = drawn is null ? null : Painter.Moved(drawn, X, Y);
            using SKPaint paint = line.Paint;
            using (pixels)
            {
                Surface.Draw(clip, X, Y, canvas => ThinLines.Fill(canvas, pixels, paint));
            }
            return;
        }
        DrawAt(line.IsNudged(scale) ? Nudge : 0, canvas => line.Draw(canvas, scale));
    }

    /// <summary>Moves what is drawn from here on right and down by so much of a pixel, however it is turned or sized.</summary>
    private static void Move(SKCanvas canvas, float by) => canvas.SetMatrix(canvas.TotalMatrix.PostConcat(SKMatrix.CreateTranslation(by, by)));

    /// <summary>Draws in its world's units, the paint's edges as they are. On a finer screen what is filled begins at the screen's own pixel: moved by a part of the program's it would begin
    /// late, with the desktop seen before it.</summary>
    public void DrawAs(SKPaint paint, Action<SKCanvas> draw, bool nudged)
    {
        paint.BlendMode = Blend;
        DrawAt(!nudged ? 0 : Surface.Scale == 1 ? Nudge : IsSmooth ? Nudge / Surface.Scale : 0, draw);
    }

    /// <summary>How what is drawn meets what is there (CompositingMode): laid over it, or in its place.</summary>
    public SKBlendMode Blend => State.Compositing == GpState.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;

    /// <param name="nudge">How far right and down it is moved, in its pixels.</param>
    private void DrawAt(float nudge, Action<SKCanvas> draw)
    {
        if (nudge != 0 && Surface.Recording is { } recording)
        {
            // A part of a pixel of whatever it is drawn on again, not of the recording's.
            SKPicture steps = Recording.Of(draw);
            DrawAt(0, canvas => recording.Late(canvas, (late, _, fine) =>
            {
                Move(late, nudge * fine);
                late.DrawPicture(steps);
            }));
            return;
        }
        using SKRegion? drawn = Drawn;
        using SKRegion? clip = drawn is null ? null : Painter.Moved(drawn, X, Y);
        Surface.Draw(clip, X, Y, canvas =>
        {
            canvas.Translate(nudge, nudge);
            SKMatrix matrix = Matrix;
            canvas.Concat(in matrix);
            draw(canvas);
        });
    }
}

/// <summary>How a Graphics draws: what Save keeps.</summary>
internal sealed record GpState
{
    /// <summary>SmoothingMode.</summary>
    public const int HighSpeed = 1, HighQuality = 2, None = 3, Antialiased = 4;

    /// <summary>CompositingMode.</summary>
    public const int SourceCopy = 1;

    public SKMatrix World { get; set; } = SKMatrix.Identity;
    public float PageScale { get; set; } = 1;

    /// <summary>GraphicsUnit: the screen's own at first (Display).</summary>
    public int PageUnit { get; set; } = 1;

    public GpRegion? Clip { get; set; }

    /// <summary>How a container's units lie in the pixels.</summary>
    public SKMatrix Outer { get; init; } = SKMatrix.Identity;

    /// <summary>What a container may draw in, in pixels: the clip there was round it; null for none.</summary>
    public SKRegion? Within { get; init; }
    public int Smoothing { get; set; } = None;

    /// <summary>PixelOffsetMode: where a pixel is taken to lie, by its middle in two of them.</summary>
    public const int HighOffset = 2, Half = 4;

    public int PixelOffset { get; set; }

    /// <summary>InterpolationMode: Bilinear at first.</summary>
    public int Interpolation { get; set; } = 3;

    public int Compositing { get; set; }
    public int Quality { get; set; }
    public int TextHint { get; set; }
    public uint Contrast { get; set; } = 4;
    public Point Origin { get; set; }
}
