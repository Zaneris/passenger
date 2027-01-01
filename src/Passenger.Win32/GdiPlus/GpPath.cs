using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A path as GDI+ keeps one: its points, each with its kind.</summary>
internal sealed class GpPath
{
    /// <summary>A point's kind (PathPointType): a figure's first, a line's end, one of a curve's three, and whether it closes the
    /// figure.</summary>
    public const byte StartKind = 0, LineKind = 1, CurveKind = 3, KindMask = 7, Closes = 0x80;

    /// <summary>Whether what it crosses twice is left out (FillMode.Alternate).</summary>
    private const int Alternate = 0;

    public List<SKPoint> Points { get; } = [];
    public List<byte> Types { get; } = [];
    public int Fill { get; set; }
    private bool starts = true;

    public void Start() => starts = true;

    public void Close()
    {
        if (Types.Count > 0)
        {
            Types[^1] |= Closes;
        }
        starts = true;
    }

    public void Line(SKPoint to)
    {
        bool first = starts || Points.Count == 0;
        if (!first && Points[^1] == to && (Types[^1] & Closes) == 0)
        {
            return;
        }
        Points.Add(to);
        Types.Add(first ? StartKind : LineKind);
        starts = false;
    }

    public void Curve(SKPoint a, SKPoint b, SKPoint to)
    {
        Points.AddRange([a, b, to]);
        Types.AddRange([CurveKind, CurveKind, CurveKind]);
    }

    public void Polygon(ReadOnlySpan<SKPoint> points)
    {
        Start();
        foreach (SKPoint point in points)
        {
            Line(point);
        }
        Close();
    }

    /// <summary>A rectangle with any width and height.</summary>
    public void Rect(SKRect r)
    {
        if (r.Width != 0 && r.Height != 0)
        {
            Polygon([new(r.Left, r.Top), new(r.Right, r.Top), new(r.Right, r.Bottom), new(r.Left, r.Bottom)]);
        }
    }

    /// <summary>The bounds of its points, those that pull its curves with them.</summary>
    public SKRect Bounds => Points.Count == 0 ? SKRect.Empty : new SKRect(Points.Min(point => point.X), Points.Min(point => point.Y), Points.Max(point => point.X), Points.Max(point => point.Y));

    /// <summary>Whether a point is in it, its edges crossed counted: one on its left or top edge is, on its right or bottom is not.</summary>
    public bool Holds(float x, float y)
    {
        GpPath flat = Clone();
        flat.Flatten(0.25f);
        int crossed = 0;
        for (int i = 0, first = 0; i < flat.Points.Count; i++)
        {
            first = (flat.Types[i] & KindMask) == StartKind ? i : first;
            bool last = i + 1 == flat.Points.Count || (flat.Types[i + 1] & KindMask) == StartKind;
            (SKPoint a, SKPoint b) = (flat.Points[i], flat.Points[last ? first : i + 1]);
            if ((a.Y > y) != (b.Y > y) && x < a.X + ((y - a.Y) * (b.X - a.X) / (b.Y - a.Y)))
            {
                crossed += Fill == Alternate ? 1 : b.Y > a.Y ? 1 : -1;
            }
        }
        return Fill == Alternate ? crossed % 2 != 0 : crossed != 0;
    }

    /// <summary>An arc as curves of at most a quarter turn, joined to what is before it by a line.</summary>
    public void Arc(SKRect r, float start, float sweep)
    {
        const float Round = 360, Quarter = MathF.PI / 2, Least = 0.0001f;
        sweep = Math.Clamp(sweep, -Round, Round);
        if (sweep == 0)
        {
            return;
        }
        (float rx, float ry) = (r.Width / 2, r.Height / 2);
        float at = Angle(start);
        float left = MathF.Abs(sweep) == Round ? MathF.Tau * MathF.Sign(sweep) : Angle(start + sweep) - at;
        Line(Place(at));
        for (float step; MathF.Abs(left) > Least; at += step, left -= step)
        {
            step = Math.Clamp(left, -Quarter, Quarter);
            float k = 4f / 3 * MathF.Tan(step / 4);
            SKPoint from = Place(at);
            SKPoint to = Place(at + step);
            Curve(new SKPoint(from.X - (k * rx * MathF.Sin(at)), from.Y + (k * ry * MathF.Cos(at))), new SKPoint(to.X + (k * rx * MathF.Sin(at + step)), to.Y - (k * ry * MathF.Cos(at + step))), to);
        }

        SKPoint Place(float t) => new(r.MidX + (rx * MathF.Cos(t)), r.MidY + (ry * MathF.Sin(t)));

        // GDI+ takes an ellipse's angles as seen from its center.
        float Angle(float degrees)
        {
            float a = degrees * MathF.PI / 180;
            float seen = MathF.Atan2(rx * MathF.Sin(a), ry * MathF.Cos(a));
            return seen + (MathF.Tau * MathF.Round((a - seen) / MathF.Tau));
        }
    }

    public void Ellipse(SKRect r)
    {
        Start();
        Arc(r, 0, 360);
        Close();
    }

    public void Pie(SKRect r, float start, float sweep)
    {
        Start();
        Line(new SKPoint(r.MidX, r.MidY));
        Arc(r, start, sweep);
        Close();
    }

    /// <summary>Curves one after another, each from the last's end: two points that pull it, then its end.</summary>
    public void Beziers(ReadOnlySpan<SKPoint> p)
    {
        Line(p[0]);
        for (int i = 1; i + 2 < p.Length; i += 3)
        {
            Curve(p[i], p[i + 1], p[i + 2]);
        }
    }

    /// <summary>A cardinal spline through points at a tension, so many of its parts from one of them.</summary>
    public void Spline(ReadOnlySpan<SKPoint> p, float tension, bool closed, int from = 0, int parts = int.MaxValue)
    {
        int n = p.Length;
        Line(p[from]);
        float t = tension / 3;
        int end = (int)Math.Min(closed ? n : n - 1, (long)from + parts);
        for (int i = from; i < end; i++)
        {
            SKPoint a = p[i];
            SKPoint b = p[(i + 1) % n];
            SKPoint before = i > 0 ? p[i - 1] : closed ? p[n - 1] : a;
            SKPoint after = i + 2 < n ? p[i + 2] : closed ? p[(i + 2) % n] : b;
            Curve(new SKPoint(a.X + (t * (b.X - before.X)), a.Y + (t * (b.Y - before.Y))), new SKPoint(b.X - (t * (after.X - a.X)), b.Y - (t * (after.Y - a.Y))), b);
        }
        if (closed)
        {
            Close();
        }
    }

    /// <param name="connect">Whether a line leads to it from the last figure, where that isn't closed.</param>
    public void Add(GpPath other, bool connect)
    {
        const byte Closed = 0x80;
        bool isJoined = connect && Types.Count > 0 && (Types[^1] & Closed) == 0;
        for (int i = 0; i < other.Points.Count; i++)
        {
            Points.Add(other.Points[i]);
            Types.Add(i == 0 && isJoined ? LineKind : other.Types[i]);
        }
        starts = other.starts;
    }

    /// <summary>Skia's own path added to it, its quadratic curves as GDI+'s.</summary>
    public void Add(SKPath path)
    {
        using SKPath.Iterator each = path.CreateIterator(false);
        SKPoint[] p = new SKPoint[4];
        for (SKPathVerb verb = each.Next(p); verb != SKPathVerb.Done; verb = each.Next(p))
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Start();
                    Line(p[0]);
                    break;
                case SKPathVerb.Line:
                    Line(p[1]);
                    break;
                case SKPathVerb.Quad:
                    Curve(Between(p[0], p[1]), Between(p[2], p[1]), p[2]);
                    break;
                case SKPathVerb.Cubic:
                    Curve(p[1], p[2], p[3]);
                    break;
                case SKPathVerb.Close:
                    Close();
                    break;
            }
        }

        static SKPoint Between(SKPoint from, SKPoint to) => new(from.X + ((to.X - from.X) * 2 / 3), from.Y + ((to.Y - from.Y) * 2 / 3));
    }

    public void Transform(SKMatrix matrix)
    {
        for (int i = 0; i < Points.Count; i++)
        {
            Points[i] = matrix.MapPoint(Points[i]);
        }
    }

    public SKPath Skia()
    {
        using SKPathBuilder path = new() { FillType = Fill == Alternate ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        for (int i = 0; i < Points.Count; i++)
        {
            switch (Types[i] & KindMask)
            {
                case StartKind:
                    path.MoveTo(Points[i]);
                    break;
                case LineKind:
                    path.LineTo(Points[i]);
                    break;
                case CurveKind when i + 2 < Points.Count:
                    path.CubicTo(Points[i], Points[i + 1], Points[i + 2]);
                    i += 2;
                    break;
            }
            if ((Types[i] & Closes) != 0)
            {
                path.Close();
            }
        }
        return path.Detach();
    }

    public GpPath Clone()
    {
        GpPath clone = new() { Fill = Fill, starts = starts };
        clone.Points.AddRange(Points);
        clone.Types.AddRange(Types);
        return clone;
    }

    /// <summary>The order of its points turned about, each figure from its end.</summary>
    public void Reverse()
    {
        List<SKPoint> points = [];
        List<byte> types = [];
        foreach ((int from, int to) in Figures().Reverse())
        {
            bool closed = (Types[to] & Closes) != 0;
            for (int i = to; i >= from; i--)
            {
                points.Add(Points[i]);
                types.Add(i == to ? StartKind : (byte)(Types[i + 1] & KindMask));
            }
            types[^1] |= closed ? Closes : (byte)0;
        }
        Points.Clear();
        Types.Clear();
        Points.AddRange(points);
        Types.AddRange(types);
    }

    /// <summary>Each figure's first point and last.</summary>
    private IEnumerable<(int From, int To)> Figures()
    {
        int from = 0;
        for (int i = 1; i <= Types.Count; i++)
        {
            if (i == Types.Count || (Types[i] & KindMask) == StartKind)
            {
                yield return (from, i - 1);
                from = i;
            }
        }
    }

    /// <summary>Its curves as lines, no further from them than a distance.</summary>
    public void Flatten(float flatness)
    {
        GpPath flat = new();
        for (int i = 0; i < Points.Count; i++)
        {
            int kind = Types[i] & KindMask;
            if (kind == StartKind)
            {
                flat.Start();
                flat.Line(Points[i]);
            }
            else if (kind == CurveKind && i + 2 < Points.Count)
            {
                (SKPoint a, SKPoint b, SKPoint c, SKPoint d) = (Points[i - 1], Points[i], Points[i + 1], Points[i + 2]);
                int parts = (int)Math.Clamp(MathF.Ceiling(MathF.Sqrt((SKPoint.Distance(a, b) + SKPoint.Distance(b, c) + SKPoint.Distance(c, d)) / Math.Max(flatness, 0.01f) / 4)), 1, 64);
                for (int j = 1; j <= parts; j++)
                {
                    float t = j / (float)parts;
                    float s = 1 - t;
                    flat.Line(new SKPoint((s * s * s * a.X) + (3 * s * s * t * b.X) + (3 * s * t * t * c.X) + (t * t * t * d.X), (s * s * s * a.Y) + (3 * s * s * t * b.Y) + (3 * s * t * t * c.Y) + (t * t * t * d.Y)));
                }
                i += 2;
            }
            else
            {
                flat.Line(Points[i]);
            }
            if ((Types[i] & Closes) != 0)
            {
                flat.Close();
            }
        }
        Points.Clear();
        Types.Clear();
        Points.AddRange(flat.Points);
        Types.AddRange(flat.Types);
    }
}
