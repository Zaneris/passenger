using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A device context: what it draws on and from where, the region it may draw in, and what is chosen into it.</summary>
internal sealed class DeviceContext(Surface surface, int x, int y, SKRegion? visible) : IGivenBack
{
    private Surface surface = surface;
    private readonly Stack<DeviceContextState> saved = new();

    public nint Handle { get; private set; }

    /// <summary>What it draws on, held while it has a handle.</summary>
    public Surface Surface
    {
        get => surface;
        set
        {
            value.Hold();
            (Surface before, surface) = (surface, value);
            before.LetGo();
        }
    }

    /// <summary>The surface's point its own origin lies at.</summary>
    public int X { get; } = x;

    public int Y { get; } = y;

    /// <summary>The region the system lets it draw in, in the surface's units: its window's own, less what stands over it.</summary>
    public SKRegion? Visible { get; set; } = visible;

    public Window? Window { get; init; }

    /// <summary>What it prints, where it is a printer's; null for a screen's.</summary>
    public PrintJob? Printing { get; init; }

    /// <summary>One of memory alone, drawing on the bitmap chosen into it.</summary>
    public bool IsMemory { get; init; }

    public DeviceContextState State { get; private set; } = new();

    public static DeviceContext? Of(nint handle) => Handles.Of<DeviceContext>(handle);

    public static DeviceContext Add(DeviceContext context)
    {
        context.Handle = Handles.Add(context);
        context.surface.Hold();
        return context;
    }

    public void GivenBack() => surface.LetGo();

    public int Save()
    {
        saved.Push(State with { Clip = State.Clip is null ? null : new SKRegion(State.Clip) });
        return saved.Count;
    }

    /// <summary>Takes a state back: one by its number, or so many before this one where it is negative.</summary>
    public bool Restore(int to)
    {
        int level = to < 0 ? saved.Count + to + 1 : to;
        if (level < 1 || level > saved.Count)
        {
            return false;
        }
        nint before = State.Bitmap;
        while (saved.Count >= level)
        {
            State = saved.Pop();
        }
        if (IsMemory && State.Bitmap != before && Handles.Of<GdiBitmap>(State.Bitmap == 0 ? Stock.Bitmap : State.Bitmap) is { } bitmap)
        {
            Surface = bitmap.Surface;
        }
        return true;
    }

    /// <summary>The surface's point a logical point of (0, 0) lies at.</summary>
    public Point Offset => new(X + State.Viewport.X - State.WindowOrigin.X, Y + State.Viewport.Y - State.WindowOrigin.Y);

    /// <summary>What it may draw in, in the surface's units: the system's region within its own.</summary>
    public SKRegion? Clip
    {
        get
        {
            if (State.Clip is null)
            {
                return Visible;
            }
            SKRegion clip = new(State.Clip);
            if (Visible is not null)
            {
                clip.Op(Visible, SKRegionOperation.Intersect);
            }
            return clip;
        }
    }

    public GdiFont Font => Handles.Of<GdiFont>(State.Font) ?? Stock.System;

    /// <summary>Where a brush's pattern begins.</summary>
    public Point BrushOrigin => new(State.BrushOrigin.X - Offset.X, State.BrushOrigin.Y - Offset.Y);

    public void Draw(Action<SKCanvas> draw) => Surface.Draw(Clip, Offset.X, Offset.Y, draw);

    /// <summary>Draws lines, which on a recording are a pixel wide at least wherever that is drawn again.</summary>
    public void Draw(SKPaint line, Action<SKCanvas, SKPaint> draw)
    {
        if (Surface.Recording is not { } recording)
        {
            Draw(canvas => draw(canvas, line));
            return;
        }
        SKPaint kept = line.Clone();
        float width = line.StrokeWidth;
        Draw(canvas => recording.Late(canvas, (late, scale, _) =>
        {
            kept.StrokeWidth = Math.Max(width, 1 / Math.Max(scale, 0.0001f));
            draw(late, kept);
        }));
    }

    public void Fill(Rect area, GdiBrush brush)
    {
        if (brush.IsHatch && State.BackMode == DeviceContextState.Opaque)
        {
            Fill(area, State.BackColor);
        }
        if (!brush.IsHollow)
        {
            using SKPaint paint = PaintOf(brush);
            Draw(canvas => canvas.DrawRect(area, paint));
        }
    }

    /// <summary>What a brush paints with here: a pattern of one bit has its zeros in the color of the text and its ones in that of its ground.</summary>
    public SKPaint PaintOf(GdiBrush brush)
    {
        SKPaint paint = brush.Paint(BrushOrigin);
        if (brush.IsOfTwo)
        {
            (SKColor text, SKColor back) = (State.TextColor, State.BackColor);
            paint.ColorFilter = SKColorFilter.CreateTable(Between(byte.MinValue, byte.MaxValue), Between(text.Red, back.Red), Between(text.Green, back.Green), Between(text.Blue, back.Blue));
        }
        return paint;

        static byte[] Between(byte from, byte to) => [.. Enumerable.Range(0, byte.MaxValue + 1).Select(at => (byte)(from + ((to - from) * at / byte.MaxValue)))];
    }

    public void Fill(Rect area, SKColor color)
    {
        using SKPaint paint = new() { Color = color };
        Draw(canvas => canvas.DrawRect(area, paint));
    }

    /// <summary>Cuts what it may draw in to a rectangle of its own units.</summary>
    public void ClipTo(Rect area)
    {
        SKRegion clip = State.Clip is null ? new SKRegion(area.Offset(Offset.X, Offset.Y)) : new SKRegion(State.Clip);
        clip.Op(area.Offset(Offset.X, Offset.Y), SKRegionOperation.Intersect);
        State.Clip = clip;
    }
}

/// <summary>What is chosen into a device context and how it draws: what SaveDC keeps.</summary>
internal sealed record DeviceContextState
{
    public const int Transparent = 1, Opaque = 2, TextMode = 1, CopyPen = 13, Halftone = 4;

    /// <summary>How a picture is made smaller or larger: only Halftone blends its pixels.</summary>
    public int StretchMode { get; set; } = 1;

    /// <summary>The clip it was given, in the surface's units; null for all it may draw in.</summary>
    public SKRegion? Clip { get; set; }

    public Point Viewport { get; set; }
    public Point WindowOrigin { get; set; }
    public Point BrushOrigin { get; set; }
    public Point Position { get; set; }
    public nint Font { get; set; } = Stock.SystemHandle;
    public nint Brush { get; set; } = Stock.WhiteBrush;
    public nint Pen { get; set; } = Stock.BlackPen;
    public nint Bitmap { get; set; }
    public SKColor TextColor { get; set; } = SKColors.Black;
    public SKColor BackColor { get; set; } = SKColors.White;
    public int BackMode { get; set; } = Opaque;
    public uint Align { get; set; }
    public int MixMode { get; set; } = CopyPen;
    public int MapMode { get; set; } = TextMode;
}

/// <summary>The objects the system keeps for every program (GetStockObject), by their numbers.</summary>
internal static class Stock
{
    private const uint Silver = 0xC0C0C0, Gray = 0x808080, DarkGray = 0x404040;

    /// <summary>The font a new device context holds: bold, sixteen pixels high.</summary>
    public static readonly GdiFont System = new(FontDescribed.Of("System", 16, 700, italic: false)) { IsStock = true };

    public static readonly nint SystemHandle = Handles.Add(System);
    public static readonly nint WhiteBrush = Brush(0xFFFFFF);
    public static readonly nint BlackPen = Handles.Add(new GdiPen(0, 1, SKColors.Black) { IsStock = true });

    /// <summary>The one-pixel bitmap a new device context of memory holds.</summary>
    public static readonly nint Bitmap = Handles.Add(new GdiBitmap(Surface.Of(1, 1, 1, opaque: true)) { IsStock = true, BitCount = 1 });

    private static readonly nint Dialog = Handles.Add(new GdiFont(FontDescribed.Of("MS Shell Dlg", -11, 400, italic: false)) { IsStock = true });
    private static readonly nint Hollow = Handles.Add(new GdiBrush(SKColors.Transparent) { IsHollow = true, IsStock = true });

    private static readonly nint[] Objects =
    [
        WhiteBrush, Brush(Silver), Brush(Gray), Brush(DarkGray), Brush(0), Hollow, Handles.Add(new GdiPen(0, 1, SKColors.White) { IsStock = true }), BlackPen,
        Handles.Add(new GdiPen(5, 1, SKColors.Black) { IsStock = true }), 0, SystemHandle, SystemHandle, SystemHandle, SystemHandle, SystemHandle,
        Handles.Add(new GdiPalette { IsStock = true }), SystemHandle, Dialog, WhiteBrush, BlackPen,
    ];

    private static nint Brush(uint rgb) => Handles.Add(new GdiBrush(new SKColor(0xFF000000 | rgb)) { IsStock = true });

    public static nint Of(int index) => index >= 0 && index < Objects.Length ? Objects[index] : 0;
}
