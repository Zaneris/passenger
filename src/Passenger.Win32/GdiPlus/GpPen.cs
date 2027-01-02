using SkiaSharp;

namespace Passenger.Win32;

internal sealed class GpPen : IGivenBack
{
    public void GivenBack() => (Brush as IGivenBack)?.GivenBack();

    /// <summary>DashStyle.Custom, the program's own lengths.</summary>
    public const int OwnDashes = 5;

    /// <summary>PenAlignment.Inset: the whole line inside what it goes round.</summary>
    public const int Inset = 1;

    private GpBrush brush = new GpSolid(0xFF000000);

    /// <summary>The pen's own.</summary>
    public GpBrush Brush { get => brush; init => brush = value; }

    /// <summary>Has another brush from now on, and lets go of what the one before holds.</summary>
    public void Take(GpBrush other)
    {
        GivenBack();
        brush = other;
    }
    public float Width { get; set; } = 1;
    public int DashStyle { get; set; }
    public float[] Dashes { get; set; } = [];
    public float DashOffset { get; set; }
    public int DashCap { get; set; }
    public int StartCap { get; set; }
    public int EndCap { get; set; }
    public GpCap? OwnStart { get; set; }
    public GpCap? OwnEnd { get; set; }
    public int Join { get; set; }
    public float Miter { get; set; } = 10;
    public int Alignment { get; set; }
    public float[] Compound { get; set; } = [];
    public SKMatrix Matrix { get; set; } = SKMatrix.Identity;

    /// <summary>Its paint where a unit is so many pixels: no line is drawn thinner than one.</summary>
    public SKPaint Paint(float scale)
    {
        const int Bevel = 1, Rounded = 2, Square = 1, Round = 2;
        SKPaint paint = Brush.Paint();
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = Math.Max(Width, 1 / Math.Max(scale, 0.0001f));
        paint.StrokeMiter = Miter;
        paint.StrokeJoin = Join switch { Bevel => SKStrokeJoin.Bevel, Rounded => SKStrokeJoin.Round, _ => SKStrokeJoin.Miter };
        paint.StrokeCap = !Ends.AreSimple(this) ? SKStrokeCap.Butt : StartCap switch { Square => SKStrokeCap.Square, Round => SKStrokeCap.Round, _ => SKStrokeCap.Butt };
        float[] dashes = DashLengths;
        if (dashes.Length > 0)
        {
            dashes = [.. (dashes.Length % 2 == 0 ? dashes : [.. dashes, .. dashes]).Select(length => length * paint.StrokeWidth)];
            paint.PathEffect = SKPathEffect.CreateDash(dashes, DashOffset * paint.StrokeWidth);
        }
        return paint;
    }

    /// <summary>Each dash and the gap after it, in widths of the line.</summary>
    public float[] DashLengths => DashStyle switch { 1 => [3, 1], 2 => [1, 1], 3 => [3, 1, 1, 1], 4 => [3, 1, 1, 1, 1, 1], OwnDashes => Dashes, _ => [] };

    public GpPen Clone()
    {
        GpPen pen = (GpPen)MemberwiseClone();
        pen.brush = Brush.Clone();
        return pen;
    }
}
