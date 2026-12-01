using Avalonia;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>An edge between two nodes of a graph, drawn one way wherever a graph is (the Aspire graph, the dependency map):
/// a curve from its start to its end bent through two points, and its head's sides drawn back from the end along the
/// curve's last stretch.</summary>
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

    /// <summary>Where a head's two sides end, drawn back from <paramref name="end"/> toward <paramref name="second"/>, the
    /// curve's last point it bends through.</summary>
    public static (Point Left, Point Right) Head(Point second, Point end)
    {
        Vector back = second - end;
        double length = Math.Max(1, Math.Sqrt((back.X * back.X) + (back.Y * back.Y)));
        Vector along = back / length * HeadLength;
        Vector across = new Vector(-along.Y, along.X) * HeadSpread;
        return (end + along + across, end + along - across);
    }
}
