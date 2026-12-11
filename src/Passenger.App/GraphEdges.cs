using Avalonia;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>An edge between two nodes of a graph, drawn one way wherever a graph is (the Aspire graph, the dependency map,
/// a class diagram): a curve from its start to its end bent through two points, and its head's sides drawn back from the
/// end along the curve's last stretch, the head open, filled or a hollow triangle.</summary>
public static class GraphEdges
{
    /// <summary>How long a head's sides run back from the end.</summary>
    private const double HeadLength = 7;

    /// <summary>How far a head's sides stand apart, for each of their length.</summary>
    private const double HeadSpread = 0.55;

    public static void Curve(DrawingContext context, IPen pen, Point start, Point first, Point second, Point end)
    {
        StreamGeometry curve = new();
        using (StreamGeometryContext draw = curve.Open())
        {
            draw.BeginFigure(start, false);
            draw.CubicBezierTo(first, second, end);
            draw.EndFigure(false);
        }
        context.DrawGeometry(null, pen, curve);
    }

    /// <summary>An open head, its two sides drawn; <paramref name="doubled"/>, a second behind it, as a head for several.</summary>
    public static void Open(DrawingContext context, IPen pen, Point second, Point end, bool doubled = false)
    {
        (Point left, Point right) = Head(second, end);
        context.DrawLine(pen, end, left);
        context.DrawLine(pen, end, right);
        if (doubled)
        {
            Vector back = ((left + right) / 2) - end;
            context.DrawLine(pen, end + back, left + back);
            context.DrawLine(pen, end + back, right + back);
        }
    }

    /// <summary>A head filled whole.</summary>
    public static void Filled(DrawingContext context, IBrush brush, Point second, Point end)
    {
        (Point left, Point right) = Head(second, end);
        context.DrawGeometry(brush, null, Triangle(end, left, right));
    }

    /// <summary>A hollow triangle, a head's sides drawn out to its base and closed, larger than an open head, filled with the
    /// ground it is drawn on.</summary>
    public static void Hollow(DrawingContext context, IBrush ground, IPen pen, Point second, Point end)
    {
        (Point left, Point right) = Head(second, end);
        Vector back = ((left + right) / 2) - end;
        context.DrawGeometry(ground, pen, Triangle(end, end + ((left - end + back) * 0.9), end + ((right - end + back) * 0.9)));
    }

    private static StreamGeometry Triangle(Point tip, Point left, Point right)
    {
        StreamGeometry triangle = new();
        using (StreamGeometryContext draw = triangle.Open())
        {
            draw.BeginFigure(tip, true);
            draw.LineTo(left);
            draw.LineTo(right);
            draw.EndFigure(true);
        }
        return triangle;
    }

    /// <summary>Where a head's two sides end, drawn back from <paramref name="end"/> toward <paramref name="second"/>, the
    /// curve's last point it bends through.</summary>
    private static (Point Left, Point Right) Head(Point second, Point end)
    {
        Vector back = second - end;
        double length = Math.Max(1, Math.Sqrt((back.X * back.X) + (back.Y * back.Y)));
        Vector along = back / length * HeadLength;
        Vector across = new Vector(-along.Y, along.X) * HeadSpread;
        return (end + along + across, end + along - across);
    }
}
