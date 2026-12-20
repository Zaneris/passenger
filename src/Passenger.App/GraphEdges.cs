using Avalonia;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>An edge between two nodes of a graph, drawn one way wherever a graph is (<see cref="GraphPicture{TNode}"/>: the
/// Aspire graph, the dependency map, a class diagram, a schema's diagram): run the one way <see cref="WayOf"/> lays, a curve
/// from its start to its end bent through two points, and its head's sides drawn back from the end along the curve's last
/// stretch, the head open, filled or a hollow triangle.</summary>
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

    /// <summary>The way an edge runs between two boxes, every graph's one router: from the side of <paramref name="from"/>
    /// facing <paramref name="to"/>, out of the top or bottom where one stands wholly above the other and <paramref name="fromRow"/>
    /// is false, else out of a side at <paramref name="startY"/> into a side at <paramref name="endY"/>, round the boxes' side
    /// where they overlap across and <paramref name="roundSides"/> holds; bowing past the boxes of <paramref name="standing"/>
    /// its curve would cross, to whichever side clears them nearer: above or below side to side, else left or right.</summary>
    public static (Point Start, Point First, Point Second, Point End) WayOf(Rect from, Rect to, double startY, double endY, bool fromRow, bool roundSides,
        IEnumerable<Rect> standing)
    {
        Point start;
        Point end;
        Vector bend;
        bool sideways = false;
        if (!fromRow && to.Y >= from.Bottom)
        {
            start = new Point(from.X + (from.Width / 2), from.Bottom);
            end = new Point(to.X + (to.Width / 2), to.Y);
            bend = new Vector(0, Math.Max(16, (end.Y - start.Y) / 2));
        }
        else if (!fromRow && to.Bottom <= from.Y)
        {
            start = new Point(from.X + (from.Width / 2), from.Y);
            end = new Point(to.X + (to.Width / 2), to.Bottom);
            bend = new Vector(0, -Math.Max(16, (start.Y - end.Y) / 2));
        }
        else if (roundSides && to.X < from.Right && to.Right > from.X)
        {
            bool right = to.Right > from.Right;
            start = new Point(right ? from.Right : from.X, startY);
            end = new Point(right ? to.Right : to.X, endY);
            double side = right ? Math.Max(from.Right, to.Right) + Gaps.Group : Math.Min(from.X, to.X) - Gaps.Group;
            return (start, new Point(side, start.Y), new Point(side, end.Y), end);
        }
        else
        {
            bool right = to.X >= from.Right;
            sideways = true;
            start = new Point(right ? from.Right : from.X, startY);
            end = new Point(right ? to.X : to.Right, endY);
            bend = new Vector(right ? Math.Max(16, (end.X - start.X) / 2) : -Math.Max(16, (start.X - end.X) / 2), 0);
        }
        IReadOnlyCollection<Rect> others = standing as IReadOnlyCollection<Rect> ?? [.. standing];
        (Point First, Point Second, double Off, bool Clear)? ahead = Bowed(start, end, bend, sideways, others, 1);
        if (ahead is not { } one)
        {
            return (start, start + bend, end - bend, end);
        }
        (Point First, Point Second, double Off, bool Clear) other = Bowed(start, end, bend, sideways, others, -1) ?? one;
        (Point First, Point Second, double Off, bool Clear) way = one.Clear != other.Clear ? (one.Clear ? one : other) : one.Off <= other.Off ? one : other;
        return (start, way.First, way.Second, end);
    }

    /// <summary>An edge's bends bowed to one side, below or right where <paramref name="side"/> is 1, above or left where -1, as
    /// far as clears each box its curve would cross, then each the bow meets: none where it crosses none; how far the bends
    /// stand off the middle of its ends, and whether it came clear within eight rounds.</summary>
    private static (Point First, Point Second, double Off, bool Clear)? Bowed(Point start, Point end, Vector bend, bool sideways,
        IReadOnlyCollection<Rect> standing, int side)
    {
        Point first = start + bend;
        Point second = end - bend;
        double? reach = null;
        for (int round = 0; round < 8; round++)
        {
            double? needed = null;
            foreach (Rect box in standing)
            {
                for (int step = 1; step < 16; step++)
                {
                    double at = step / 16.0;
                    double back = 1 - at;
                    Point on = (start * (back * back * back)) + (first * (3 * back * back * at)) + (second * (3 * back * at * at)) + (end * (at * at * at));
                    if (!box.Contains(on))
                    {
                        continue;
                    }
                    double edge = sideways ? (side > 0 ? box.Bottom + Gaps.Group : box.Y - Gaps.Group) : (side > 0 ? box.Right + Gaps.Group : box.X - Gaps.Group);
                    // With both bends at reach, the curve stands 3t(1-t) of the way there from its ends' mix.
                    double ends = sideways ? (start.Y * back * back * back) + (end.Y * at * at * at) : (start.X * back * back * back) + (end.X * at * at * at);
                    double want = (edge - ends) / (3 * back * at);
                    needed = needed is not { } most ? want : side > 0 ? Math.Max(most, want) : Math.Min(most, want);
                }
            }
            if (needed is not { } further)
            {
                return reach is { } clear ? (first, second, Off(clear), true) : null;
            }
            reach = reach is { } was ? (side > 0 ? Math.Max(was, further) : Math.Min(was, further)) : further;
            (first, second) = sideways ? (new Point(start.X + bend.X, reach.Value), new Point(end.X - bend.X, reach.Value))
                : (new Point(reach.Value, start.Y + bend.Y), new Point(reach.Value, end.Y - bend.Y));
        }
        return (first, second, Off(reach!.Value), false);

        double Off(double at) => Math.Abs(at - (sideways ? (start.Y + end.Y) / 2 : (start.X + end.X) / 2));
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
