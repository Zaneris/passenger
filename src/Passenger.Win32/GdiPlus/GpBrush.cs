using SkiaSharp;

namespace Passenger.Win32;

internal abstract class GpBrush
{
    /// <summary>Its kind's number (BrushType).</summary>
    public abstract int Kind { get; }

    /// <summary>A paint of it, its shader laid in the units of the Graphics it is drawn on.</summary>
    public abstract SKPaint Paint();

    public abstract GpBrush Clone();
}

/// <summary>A brush laid somewhere of its own: moved, turned or scaled, and going on past its place in its own way.</summary>
internal abstract class GpPlacedBrush : GpBrush
{
    public SKMatrix Matrix { get; set; } = SKMatrix.Identity;

    public int WrapMode { get; set; }

    public override GpBrush Clone() => (GpBrush)MemberwiseClone();
}

internal sealed class GpSolid(uint argb) : GpBrush
{
    public uint Argb { get; set; } = argb;

    public override int Kind => 0;

    public override SKPaint Paint() => new() { Color = new SKColor(Argb) };

    public override GpBrush Clone() => new GpSolid(Argb);
}

internal sealed class GpHatch(int style, uint fore, uint back) : GpBrush
{
    private const int Forward = 2, Backward = 3, Crossed = 5;

    public int Style { get; } = style;
    public uint Fore { get; } = fore;
    public uint Back { get; } = back;

    public override int Kind => 1;

    public override SKPaint Paint()
    {
        using SKBitmap tile = new(Hatches.Side, Hatches.Side, SKColorType.Bgra8888, SKAlphaType.Premul);
        byte[] rows = Hatches.Rows(Style);
        for (int y = 0; y < Hatches.Side; y++)
        {
            for (int x = 0; x < Hatches.Side; x++)
            {
                tile.SetPixel(x, y, Style is Forward or Backward or Crossed ? Mixed(Slanted(x, y)) : new SKColor((rows[y] & (0x80 >> x)) != 0 ? Fore : Back));
            }
        }
        return new SKPaint { Shader = SKShader.CreateBitmap(tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat) };
    }

    /// <summary>How much of a pixel the slanted lines cover, whose edges alone of all the patterns are smooth.</summary>
    private float Slanted(int x, int y)
    {
        const float Line = 0.92f, Beside = 0.25f;
        float forward = Style == Backward ? 0 : Cover(x - y);
        return Math.Max(forward, Style == Forward ? 0 : Cover(x + y - (Hatches.Side - 1)));

        static float Cover(int away) => (away & (Hatches.Side - 1)) switch { 0 => Line, 1 or Hatches.Side - 1 => Beside, _ => 0 };
    }

    private SKColor Mixed(float share)
    {
        (SKColor fore, SKColor back) = (new SKColor(Fore), new SKColor(Back));
        return new SKColor(Of(fore.Red, back.Red), Of(fore.Green, back.Green), Of(fore.Blue, back.Blue), Of(fore.Alpha, back.Alpha));

        byte Of(byte over, byte under) => (byte)MathF.Round(under + ((over - under) * share));
    }

    public override GpBrush Clone() => new GpHatch(Style, Fore, Back);
}

/// <summary>How a gradient's two colors are mixed on the way (each share of the second, where it is so), and the colors it passes
/// in their place.</summary>
internal sealed record GpBlend
{
    public (float[] Shares, float[] Places)? Mixed { get; init; }
    public (uint[] Colors, float[] Places)? Passed { get; init; }

    /// <summary>The colors from one to another, and where each is.</summary>
    public (SKColor[] Colors, float[] Places) Between(uint first, uint last)
    {
        if (Passed is { } passed)
        {
            return ([.. passed.Colors.Select(color => new SKColor(color))], passed.Places);
        }
        (SKColor from, SKColor to) = (new SKColor(first), new SKColor(last));
        return Mixed is { Shares.Length: > 1 } mixed ? ([.. mixed.Shares.Select(share => Mix(from, to, share))], mixed.Places) : ([from, to], [0, 1]);
    }

    private static SKColor Mix(SKColor a, SKColor b, float share)
    {
        byte Of(byte from, byte to) => (byte)Math.Clamp(from + ((to - from) * share), 0, 255);
        return new SKColor(Of(a.Red, b.Red), Of(a.Green, b.Green), Of(a.Blue, b.Blue), Of(a.Alpha, b.Alpha));
    }

    /// <summary>A blend rising as a bell does to a place and falling from it.</summary>
    public static GpBlend Bell(float focus, float most)
    {
        const int Steps = 32;
        List<float> shares = [];
        List<float> places = [];
        for (int i = 0; i <= Steps && focus > 0; i++)
        {
            shares.Add(Risen(i));
            places.Add(i / (float)Steps * focus);
        }
        for (int i = focus > 0 ? 1 : 0; i <= Steps && focus < 1; i++)
        {
            shares.Add(Risen(Steps - i));
            places.Add(focus + (i / (float)Steps * (1 - focus)));
        }
        return new GpBlend { Mixed = ([.. shares], [.. places]) };

        float Risen(int step) => most * (1 - MathF.Cos(step / (float)Steps * MathF.PI)) / 2;
    }

    /// <summary>A blend rising straight to a place and falling from it.</summary>
    public static GpBlend Straight(float focus, float most) => new()
    {
        Mixed = focus switch { <= 0 => ([most, 0], [0, 1]), >= 1 => ([0, most], [0, 1]), _ => ([0, most, 0], [0, focus, 1]) },
    };
}

/// <summary>How a brush goes on past its own place (WrapMode).</summary>
internal static class Wrap
{
    public const int Tile = 0, FlipAcross = 1, FlipDown = 2, FlipBoth = 3, Clamp = 4;

    public static (SKShaderTileMode Across, SKShaderTileMode Down) Of(int wrap) => wrap switch
    {
        FlipAcross => (SKShaderTileMode.Mirror, SKShaderTileMode.Repeat),
        FlipDown => (SKShaderTileMode.Repeat, SKShaderTileMode.Mirror),
        FlipBoth => (SKShaderTileMode.Mirror, SKShaderTileMode.Mirror),
        Clamp => (SKShaderTileMode.Decal, SKShaderTileMode.Decal),
        _ => (SKShaderTileMode.Repeat, SKShaderTileMode.Repeat),
    };
}

/// <summary>A gradient across a rectangle from its left to its right, turned about its middle by its matrix so its colors' lines
/// cover the rectangle at an angle: what a program asks of the matrix is that turn.</summary>
internal sealed class GpLine(RectF area) : GpPlacedBrush
{
    private const float Corner = 0.5f, Hair = 0.001f;

    public RectF Area { get; } = area;
    public uint First { get; set; }
    public uint Last { get; set; }
    public bool Gamma { get; set; }
    public GpBlend Blend { get; set; } = new();

    public override int Kind => 4;

    /// <summary>A gradient at an angle in degrees, or at that angle in the rectangle's own proportions.</summary>
    public static GpLine Across(RectF area, float angle, bool scales = false)
    {
        (float sin, float cos) = MathF.SinCos(angle * MathF.PI / 180);
        (float width, float height) = (Math.Max(area.Width, float.Epsilon), Math.Max(area.Height, float.Epsilon));
        (float across, float down) = scales ? (1, 1) : (width, height);
        // How long the rectangle is along the angle and across it.
        (float along, float beside) = (MathF.Abs(across * cos) + MathF.Abs(down * sin), MathF.Abs(across * sin) + MathF.Abs(down * cos));
        SKMatrix turned = scales
            ? new SKMatrix(along * cos, -beside * sin * width / height, 0, along * sin * height / width, beside * cos, 0, 0, 0, 1)
            : new SKMatrix(along * cos / width, -beside * sin / height, 0, along * sin / width, beside * cos / height, 0, 0, 0, 1);
        SKPoint middle = new(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        SKPoint moved = turned.MapPoint(middle);
        (turned.TransX, turned.TransY) = (middle.X - moved.X, middle.Y - moved.Y);
        return new GpLine(area) { Matrix = turned };
    }

    public override SKPaint Paint()
    {
        (SKColor[] colors, float[] places) = Blend.Between(First, Last);
        SKShaderTileMode tile = WrapMode switch { Wrap.Tile => SKShaderTileMode.Repeat, Wrap.Clamp => SKShaderTileMode.Decal, _ => SKShaderTileMode.Mirror };
        // GDI+ takes a pixel by its corner, and one turned or of colors of its own begins a hair late: its first line is its last color.
        bool late = WrapMode == Wrap.Tile && (!Matrix.IsIdentity || Blend.Passed is not null);
        float corner = late ? Corner + Hair : Corner;
        SKMatrix placed = SKMatrix.CreateTranslation(corner, corner).PreConcat(Matrix);
        return new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(Area.X, 0), new SKPoint(Area.X + Area.Width, 0), colors, places, tile, placed) };
    }
}

/// <summary>A part of a picture, repeated.</summary>
internal sealed class GpTexture : GpPlacedBrush, IGivenBack
{
    private readonly SKRectI part;

    /// <param name="image">The picture, the texture's own, which its clones share: the last of them given back frees it.</param>
    public GpTexture(GpImage image, SKRectI part)
    {
        (Image, this.part) = (image, part);
        image.Surface.Hold();
        image.Surface.Leave();
    }

    public GpImage Image { get; }

    public override GpBrush Clone()
    {
        Image.Surface.Hold();
        return base.Clone();
    }

    public void GivenBack() => Image.Surface.LetGo();

    public override int Kind => 2;

    public override SKPaint Paint()
    {
        using SKImage whole = SKImage.FromBitmap(Image.Surface.Plain);
        using SKImage cut = whole.Subset(part);
        (SKShaderTileMode across, SKShaderTileMode down) = Wrap.Of(WrapMode);
        // Its own pixels where it is as large as it is drawn, not a mix of those beside each other.
        bool plain = Matrix.ScaleX == 1 && Matrix.ScaleY == 1 && Matrix.SkewX == 0 && Matrix.SkewY == 0;
        return new SKPaint { Shader = cut.ToShader(across, down, new SKSamplingOptions(plain ? SKFilterMode.Nearest : SKFilterMode.Linear), Matrix) };
    }
}

/// <summary>A gradient from a path's edge to its middle, each of its points of a color of its own: triangles from the edge in to the
/// middle, or to where the middle's color alone begins.</summary>
internal sealed class GpPathGradient : GpPlacedBrush
{
    private readonly GpPath flat;

    public GpPathGradient(GpPath path)
    {
        Path = path;
        flat = path.Clone();
        flat.Flatten(0.25f);
        WrapMode = Wrap.Clamp;
        using SKPath outline = path.Skia();
        Area = outline.TightBounds;
        Middle = path.Points.Count == 0 ? default : new SKPoint(path.Points.Average(point => point.X), path.Points.Average(point => point.Y));
    }

    public GpPath Path { get; }
    public SKRect Area { get; }
    public uint Center { get; set; } = 0xFFFFFFFF;
    public SKPoint Middle { get; set; }
    public uint[] Around { get; set; } = [0xFFFFFFFF];
    public GpBlend Blend { get; set; } = new();

    /// <summary>How much of the way out, across and down, is of the middle's color alone.</summary>
    public PointF Focus { get; set; }

    public override int Kind => 3;

    /// <summary>The color at a point of the edge: its own, or the last there is; a curve's between its ends'.</summary>
    private uint ColorAt(int index) => Around[Math.Min(index * Path.Points.Count / Math.Max(1, flat.Points.Count), Around.Length - 1)];

    public override SKPaint Paint()
    {
        SKRect area = Area;
        area.Inflate(1, 1);
        using SKPictureRecorder recorder = new();
        Draw(recorder.BeginRecording(area));
        using SKPicture picture = recorder.EndRecording();
        (SKShaderTileMode across, SKShaderTileMode down) = Wrap.Of(WrapMode);
        // A picture's shader begins at its tile's corner, wherever that lies.
        SKRect tile = WrapMode == Wrap.Clamp ? area : Area;
        return new SKPaint { Shader = picture.ToShader(across, down, SKFilterMode.Linear, Matrix.PreConcat(SKMatrix.CreateTranslation(tile.Left, tile.Top)), tile) };
    }

    private void Draw(SKCanvas canvas)
    {
        int count = flat.Points.Count;
        if (count < 3)
        {
            return;
        }
        List<SKPoint> corners = [];
        List<SKColor> colors = [];
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            (SKPoint here, SKPoint there) = (flat.Points[i], flat.Points[next]);
            (SKColor[] own, float[] places) = Blend.Between(ColorAt(i), Center);
            (SKColor[] other, _) = Blend.Between(ColorAt(next), Center);
            for (int stop = 0; stop + 1 < own.Length; stop++)
            {
                (SKPoint a, SKPoint b) = (Inward(here, places[stop]), Inward(there, places[stop]));
                (SKPoint c, SKPoint d) = (Inward(here, places[stop + 1]), Inward(there, places[stop + 1]));
                Triangle(a, own[stop], b, other[stop], c, own[stop + 1]);
                Triangle(b, other[stop], d, other[stop + 1], c, own[stop + 1]);
            }
            SKColor inner = own[^1];
            Triangle(Inward(here, 1), inner, Inward(there, 1), inner, Middle, inner);
        }
        using SKVertices fan = SKVertices.CreateCopy(SKVertexMode.Triangles, [.. corners], [.. colors]);
        using SKPaint paint = new() { Color = SKColors.White };
        canvas.DrawVertices(fan, SKBlendMode.Modulate, paint);

        SKPoint Inward(SKPoint edge, float part)
        {
            (float across, float down) = (1 - (part * (1 - Focus.X)), 1 - (part * (1 - Focus.Y)));
            return new SKPoint(Middle.X + ((edge.X - Middle.X) * across), Middle.Y + ((edge.Y - Middle.Y) * down));
        }

        void Triangle(SKPoint a, SKColor colorA, SKPoint b, SKColor colorB, SKPoint c, SKColor colorC)
        {
            corners.AddRange([a, b, c]);
            colors.AddRange([colorA, colorB, colorC]);
        }
    }
}
