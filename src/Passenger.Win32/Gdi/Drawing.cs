using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's lines, shapes and copies of pixels.</summary>
[Answers]
internal static unsafe class Drawing
{
    /// <summary>Raster operations: what becomes of a destination's pixels and a source's.</summary>
    private const uint Blackness = 0x00000042, Whiteness = 0x00FF0062, SourceCopy = 0x00CC0020, SourceAnd = 0x008800C6, SourcePaint = 0x00EE0086, SourceInvert = 0x00660046, NotSourceCopy = 0x00330008, SourceErase = 0x00220326, MergePaint = 0x00BB0226,
        PatternCopy = 0x00F00021, PatternInvert = 0x005A0049, DestinationInvert = 0x00550009, OperationMask = 0x00FFFFFF;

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
        if (Handles.Of<GdiBrush>(state.Brush) is { IsHollow: false } brush)
        {
            using SKPaint fill = held.PaintOf(brush);
            held.Draw(canvas => draw(canvas, bounds, fill));
        }
        if (PenOf(held) is { IsNull: false } pen)
        {
            using SKPaint stroke = pen.Paint();
            Mix(stroke, state);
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
        GdiBrush? brush = Handles.Of<GdiBrush>(held.State.Brush);
        switch (operation & OperationMask)
        {
            case Blackness:
                held.Fill(area, SKColors.Black);
                break;
            case Whiteness:
                held.Fill(area, SKColors.White);
                break;
            case PatternCopy when brush is not null:
                held.Fill(area, brush);
                break;
            case DestinationInvert:
                Turn(new SKPaint { Color = SKColors.White });
                break;
            case PatternInvert when brush is not null:
                if (!brush.IsHollow)
                {
                    Turn(held.PaintOf(brush));
                }
                break;
            default:
                Failures.Tell($"PatBlt does not answer operation 0x{operation:X8}");
                return 0;
        }
        return 1;

        // By a color or by a brush's pattern, whose white pixels turn what is there over and whose black ones leave it: a second time it is as before.
        void Turn(SKPaint by)
        {
            using SKPaint turned = by;
            turned.BlendMode = SKBlendMode.Difference;
            held.Draw(canvas => canvas.DrawRect(area, turned));
        }
    }

    /// <summary>Pixels of one device context drawn on another, stretched where their places differ in size.</summary>
    internal static void Copy(DeviceContext to, Rect at, DeviceContext from, Rect part, SKPaint? paint = null)
    {
        if (from.Window == Desk.Desktop)
        {
            (from, part) = (Painter.Screened(part), new Rect(0, 0, part.Width, part.Height));
        }
        Handles.Of<GdiBitmap>(from.State.Bitmap)?.Read();
        using SKImage? image = SKImage.FromPixelCopy(from.Surface.Bitmap.PeekPixels());
        if (image is null || at.Width == 0 || at.Height == 0)
        {
            return;
        }
        float scale = from.Surface.Scale;
        (int x, int y) = (from.Offset.X, from.Offset.Y);
        SKRect source = new((part.Left + x) * scale, (part.Top + y) * scale, (part.Right + x) * scale, (part.Bottom + y) * scale);
        bool smooth = to.Surface.Scale != scale && at.Width == part.Width && at.Height == part.Height;
        to.Draw(canvas =>
        {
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

    public static int BitBlt(nint context, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation) =>
        StretchBlt(context, x, y, width, height, source, sourceX, sourceY, width, height, operation);

    public static int StretchBlt(nint context, int x, int y, int width, int height, nint source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation)
    {
        uint asked = operation & OperationMask;
        if (asked is Blackness or Whiteness or PatternCopy or PatternInvert or DestinationInvert)
        {
            return PatBlt(context, x, y, width, height, operation);
        }
        if (DeviceContext.Of(context) is not { } to || DeviceContext.Of(source) is not { } from)
        {
            return 0;
        }
        using SKPaint? paint = asked switch
        {
            SourceCopy => null,
            SourceAnd => new SKPaint { BlendMode = SKBlendMode.Multiply },
            SourcePaint => new SKPaint { BlendMode = SKBlendMode.Plus },
            SourceInvert => new SKPaint { BlendMode = SKBlendMode.Difference },
            NotSourceCopy => new SKPaint { ColorFilter = Inverted() },
            SourceErase => new SKPaint { BlendMode = SKBlendMode.Multiply, ColorFilter = Inverted() },
            MergePaint => new SKPaint { BlendMode = SKBlendMode.Plus, ColorFilter = Inverted() },
            _ => null,
        };
        if (paint is null && asked != SourceCopy)
        {
            Failures.Tell($"StretchBlt draws operation 0x{operation:X8} as a plain copy");
        }
        Copy(to, new Rect(x, y, x + width, y + height), from, new Rect(sourceX, sourceY, sourceX + sourceWidth, sourceY + sourceHeight), paint);
        return 1;
    }

    private static SKColorFilter Inverted() => SKColorFilter.CreateHighContrast(grayscale: false, SKHighContrastConfigInvertStyle.InvertBrightness, 0);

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
