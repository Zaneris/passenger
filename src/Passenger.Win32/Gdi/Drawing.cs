using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's lines, shapes and copies of pixels.</summary>
[Answers]
internal static unsafe class Drawing
{
    /// <summary>The raster operations drawn by themselves; all others go bit by bit (<see cref="RasterOperations"/>).</summary>
    private const uint Blackness = 0x00000042, Whiteness = 0x00FF0062, SourceCopy = 0x00CC0020, PatternCopy = 0x00F00021, OperationMask = 0x00FFFFFF;

    /// <summary>Where a line one pixel wide runs within its pixel, short of its middle so Skia takes that pixel alone.</summary>
    private const float Within = 0.49f;

    public static int MoveToEx(nint context, int x, int y, Point* before)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        if (before != null)
        {
            *before = state.Position;
        }
        state.Position = new Point(x, y);
        return 1;
    }

    /// <summary>A line from where the pen stands up to a point, whose own pixel is left out.</summary>
    public static int LineTo(nint context, int x, int y)
    {
        if (DeviceContext.Of(context) is not { State: { } state } held)
        {
            return 0;
        }
        Point from = state.Position;
        state.Position = new Point(x, y);
        if (PenOf(held) is { IsNull: false } pen)
        {
            using SKPaint paint = pen.Paint();
            Mix(paint, state);
            paint.StrokeCap = SKStrokeCap.Square;
            if (IsThin(held, paint) && ThinLines.Of([(new SKPoint(from.X, from.Y), new SKPoint(x, y))], hasLast: false) is { } pixels)
            {
                using (pixels)
                {
                    held.Draw(canvas => ThinLines.Fill(canvas, pixels, paint));
                }
                return 1;
            }
            held.Draw(paint, (canvas, line) =>
            {
                (SKPoint start, SKPoint end) = (new SKPoint(from.X + Within, from.Y + Within), new SKPoint(x + Within, y + Within));
                float length = SKPoint.Distance(start, end);
                if (length > 0)
                {
                    float kept = (Math.Max(Math.Abs(x - from.X), Math.Abs(y - from.Y)) - 1f) / Math.Max(Math.Abs(x - from.X), Math.Abs(y - from.Y));
                    canvas.DrawLine(start, new SKPoint(start.X + ((end.X - start.X) * kept), start.Y + ((end.Y - start.Y) * kept)), line);
                }
            });
        }
        return 1;
    }

    /// <summary>Whether a line is to take the program's whole pixels, where those are no whole ones of the screen's.</summary>
    private static bool IsThin(DeviceContext held, SKPaint line) => ThinLines.IsBetween(held.Surface) && line is { StrokeWidth: <= 1, PathEffect: null };

    private static GdiPen? PenOf(DeviceContext context) => Handles.Of<GdiPen>(context.State.Pen);

    /// <summary>How a pen's color meets what is there (SetROP2): laid over it, or turning it about.</summary>
    private static void Mix(SKPaint paint, DeviceContextState state)
    {
        const int Black = 1, Not = 6, XorPen = 7, NotXorPen = 10, Nop = 11, White = 16;
        switch (state.MixMode)
        {
            case DeviceContextState.CopyPen:
                break;
            case Black:
                paint.Color = SKColors.Black;
                break;
            case White:
                paint.Color = SKColors.White;
                break;
            case Nop:
                paint.Color = SKColors.Transparent;
                break;
            case Not:
                (paint.Color, paint.BlendMode) = (SKColors.White, SKBlendMode.Difference);
                break;
            case XorPen:
                paint.BlendMode = SKBlendMode.Difference;
                break;
            case NotXorPen:
                (paint.Color, paint.BlendMode) = (new SKColor((byte)~paint.Color.Red, (byte)~paint.Color.Green, (byte)~paint.Color.Blue), SKBlendMode.Difference);
                break;
            default:
                Failures.Tell($"SetROP2's mode {state.MixMode} is drawn as the pen's own color");
                break;
        }
    }

    private static int Shape(nint context, Rect bounds, Action<SKCanvas, SKRect, SKPaint> draw, bool isSquare = false)
    {
        if (DeviceContext.Of(context) is not { State: { } state } held)
        {
            return 0;
        }
        if (bounds.Left == bounds.Right || bounds.Top == bounds.Bottom)
        {
            return 1;
        }
        bounds = new Rect(Math.Min(bounds.Left, bounds.Right), Math.Min(bounds.Top, bounds.Bottom), Math.Max(bounds.Left, bounds.Right), Math.Max(bounds.Top, bounds.Bottom));
        if (Handles.Of<GdiBrush>(state.Brush) is { IsHollow: false } brush)
        {
            using SKPaint fill = held.PaintOf(brush);
            held.Draw(canvas => draw(canvas, bounds, fill));
        }
        if (PenOf(held) is { IsNull: false } pen)
        {
            using SKPaint stroke = pen.Paint();
            Mix(stroke, state);
            if (stroke is { StrokeWidth: <= 1, PathEffect: null } && (bounds.Width == 1 || bounds.Height == 1))
            {
                stroke.Style = SKPaintStyle.Fill;
                held.Draw(canvas => canvas.DrawRect(bounds, stroke));
                return 1;
            }
            (SKPoint first, SKPoint last) = (new(bounds.Left, bounds.Top), new(bounds.Right - 1, bounds.Bottom - 1));
            if (isSquare && IsThin(held, stroke) && ThinLines.Of([(first, new(last.X, first.Y)), (new(last.X, first.Y), last), (last, new(first.X, last.Y)), (new(first.X, last.Y), first)], hasLast: true) is { } edges)
            {
                using (edges)
                {
                    held.Draw(canvas => ThinLines.Fill(canvas, edges, stroke));
                }
                return 1;
            }
            held.Draw(stroke, (canvas, line) => draw(canvas, new SKRect(bounds.Left + Within, bounds.Top + Within, bounds.Right - 1 + Within, bounds.Bottom - 1 + Within), line));
        }
        return 1;
    }

    public static int Rectangle(nint context, int left, int top, int right, int bottom) => Shape(context, new Rect(left, top, right, bottom), (canvas, at, paint) => canvas.DrawRect(at, paint), isSquare: true);

    public static int Ellipse(nint context, int left, int top, int right, int bottom) => Shape(context, new Rect(left, top, right, bottom), (canvas, at, paint) => canvas.DrawOval(at, paint));

    public static int RoundRect(nint context, int left, int top, int right, int bottom, int width, int height) =>
        Shape(context, new Rect(left, top, right, bottom), (canvas, at, paint) => canvas.DrawRoundRect(at, width / 2f, height / 2f, paint));

    public static int PatBlt(nint context, int x, int y, int width, int height, uint operation)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        Rect area = new(x, y, x + width, y + height);
        uint asked = operation & OperationMask;
        if (RasterOperations.AsksSource(asked))
        {
            return 0;
        }
        switch (asked)
        {
            case Blackness:
                held.Fill(area, SKColors.Black);
                break;
            case Whiteness:
                held.Fill(area, SKColors.White);
                break;
            case PatternCopy:
                if (Handles.Of<GdiBrush>(held.State.Brush) is { } brush)
                {
                    held.Fill(area, brush);
                }
                break;
            default:
                if (held.Surface.IsPage)
                {
                    Failures.Tell($"PatBlt does not draw operation 0x{asked:X8} on a page");
                    return 0;
                }
                RasterOperations.Draw(held, area, asked, null);
                break;
        }
        return 1;
    }

    /// <summary>The nearest to an operation that colors can be mixed by, for a page that is printed or recorded and keeps no pixels to take the bits of: a picture laid down in two steps, its
    /// mask and its colors, comes out as it should. None for any other.</summary>
    private static SKPaint? Mixed(uint operation) => operation switch
    {
        0x008800C6 => new SKPaint { BlendMode = SKBlendMode.Multiply },
        0x00EE0086 => new SKPaint { BlendMode = SKBlendMode.Plus },
        0x00660046 => new SKPaint { BlendMode = SKBlendMode.Difference },
        0x00330008 => new SKPaint { ColorFilter = Inverted() },
        0x00220326 => new SKPaint { BlendMode = SKBlendMode.Multiply, ColorFilter = Inverted() },
        0x00BB0226 => new SKPaint { BlendMode = SKBlendMode.Plus, ColorFilter = Inverted() },
        _ => null,
    };

    private static SKColorFilter Inverted() => SKColorFilter.CreateHighContrast(grayscale: false, SKHighContrastConfigInvertStyle.InvertBrightness, 0);

    /// <summary>Pixels of one device context drawn on another, stretched where their places differ in size, and turned around from left to right or upside down.</summary>
    internal static void Copy(DeviceContext to, Rect at, DeviceContext from, Rect part, SKPaint? paint = null, bool isTurned = false, bool isOver = false)
    {
        if (from.Window == Desk.Desktop)
        {
            (from, part) = (Painter.Screened(part), new Rect(0, 0, part.Width, part.Height));
        }
        // No more of it than is drawn, as a large one is drawn from a tile at a time.
        Handles.Of<GdiBitmap>(from.State.Bitmap)?.Read(part.Top + from.Offset.Y, part.Bottom + from.Offset.Y);
        using SKPixmap pixels = from.Surface.Bitmap.PeekPixels();
        // As they lie there, but where they are drawn on themselves, or kept by a page that is drawn later.
        using SKImage? image = from.Surface == to.Surface || to.Surface.IsPage ? SKImage.FromPixelCopy(pixels) : SKImage.FromPixels(pixels);
        if (image is null || at.Width == 0 || at.Height == 0)
        {
            return;
        }
        float scale = from.Surface.Scale;
        (int x, int y) = (from.Offset.X, from.Offset.Y);
        SKRect source = new((part.Left + x) * scale, (part.Top + y) * scale, (part.Right + x) * scale, (part.Bottom + y) * scale);
        bool isStretched = at.Width != part.Width || at.Height != part.Height, smooth = isStretched ? to.State.StretchMode == DeviceContextState.Halftone : to.Surface.Scale != scale;
        to.Draw(canvas =>
        {
            if (isTurned || isOver)
            {
                canvas.Translate(isTurned ? at.Left + at.Right : 0, isOver ? at.Top + at.Bottom : 0);
                canvas.Scale(isTurned ? -1 : 1, isOver ? -1 : 1);
            }
            if (from.Surface.IsBottomUp)
            {
                // Its lowest row is its first: read from the end and drawn turned over.
                int height = from.Surface.Bitmap.Height;
                source = new SKRect(source.Left, height - source.Bottom, source.Right, height - source.Top);
                canvas.Translate(0, at.Top + at.Bottom);
                canvas.Scale(1, -1);
            }
            canvas.DrawImage(image, source, at, new SKSamplingOptions(smooth ? SKFilterMode.Linear : SKFilterMode.Nearest), paint);
        });
    }

    public static int SetStretchBltMode(nint context, int mode)
    {
        if (mode is < 1 or > DeviceContextState.Halftone || DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        (int before, state.StretchMode) = (state.StretchMode, mode);
        return before;
    }

    public static int GetStretchBltMode(nint context) => DeviceContext.Of(context)?.State.StretchMode ?? 0;

    public static int BitBlt(nint context, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation) =>
        StretchBlt(context, x, y, width, height, source, sourceX, sourceY, width, height, operation);

    public static int StretchBlt(nint context, int x, int y, int width, int height, nint source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation)
    {
        uint asked = operation & OperationMask;
        if (!RasterOperations.AsksSource(asked))
        {
            return PatBlt(context, x, y, width, height, operation);
        }
        if (DeviceContext.Of(context) is not { } to || DeviceContext.Of(source) is not { } from)
        {
            return 0;
        }
        (Rect area, Rect part) = (new Rect(x, y, x + width, y + height), new Rect(sourceX, sourceY, sourceX + sourceWidth, sourceY + sourceHeight));
        bool isTurned = (width < 0) != (sourceWidth < 0), isOver = (height < 0) != (sourceHeight < 0);
        // A side told from its end: turned around it takes that end's own pixel too, and told so of both it is as if of neither.
        (area.Left, area.Right) = width >= 0 ? (area.Left, area.Right) : isTurned ? (area.Right + 1, area.Left + 1) : (area.Right, area.Left);
        (area.Top, area.Bottom) = height >= 0 ? (area.Top, area.Bottom) : isOver ? (area.Bottom + 1, area.Top + 1) : (area.Bottom, area.Top);
        (part.Left, part.Right, part.Top, part.Bottom) = (Math.Min(part.Left, part.Right), Math.Max(part.Left, part.Right), Math.Min(part.Top, part.Bottom), Math.Max(part.Top, part.Bottom));
        if (asked == SourceCopy || to.Surface.IsPage)
        {
            using SKPaint? mixed = Mixed(asked);
            if (mixed is null && asked != SourceCopy)
            {
                Failures.Tell($"StretchBlt draws operation 0x{asked:X8} on a page as a plain copy");
            }
            Copy(to, area, from, part, mixed, isTurned, isOver);
        }
        else
        {
            RasterOperations.Draw(to, area, asked, (over, by) => Copy(over, area.Offset(by.X, by.Y), from, part, null, isTurned, isOver));
        }
        return 1;
    }

    /// <summary>AlphaBlend by gdi32's own name for it: the source over what is there at one alpha (BLENDFUNCTION's third byte), and at
    /// each pixel's own where it asks.</summary>
    public static int GdiAlphaBlend(nint context, int x, int y, int width, int height, nint source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint blend)
    {
        if (DeviceContext.Of(context) is not { } to || DeviceContext.Of(source) is not { } from)
        {
            return 0;
        }
        if (blend >> 24 != 0)
        {
            Failures.Tell("GdiAlphaBlend takes its source's own alpha as whole");
        }
        using SKPaint paint = new() { Color = SKColors.White.WithAlpha((byte)(blend >> 16)) };
        Copy(to, new Rect(x, y, x + width, y + height), from, new Rect(sourceX, sourceY, sourceX + sourceWidth, sourceY + sourceHeight), paint);
        return 1;
    }
}
