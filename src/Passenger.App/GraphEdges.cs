using Avalonia;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>The way an edge runs (<see cref="GraphEdges.WayOf"/>): a curve from its first point to its last bent through the
/// two between, where <see cref="Curved"/>; else straight runs turning at each point between its ends, round a corner.</summary>
public sealed record EdgeWay(IReadOnlyList<Point> Points, bool Curved)
{
    public Point Start => Points[0];

    public Point End => Points[^1];

    /// <summary>The point the end is reached from, which a head lies back along.</summary>
    public Point Before => Points[^2];

    /// <summary>What it reaches: its points', a curve lying within them (by their least and most, as a union passes over a
    /// rectangle of no size).</summary>
    public Rect Bounds => new(new Point(Points.Min(point => point.X), Points.Min(point => point.Y)), new Point(Points.Max(point => point.X), Points.Max(point => point.Y)));

    /// <summary>Whether it passes through a box, but along the box's own sides.</summary>
    public bool Crosses(Rect box)
    {
        Rect inside = box.Deflate(1);
        if (Curved)
        {
            for (int step = 1; step < 32; step++)
            {
                double at = step / 32.0;
                double back = 1 - at;
                Point on = (Start * (back * back * back)) + (Points[1] * (3 * back * back * at)) + (Points[2] * (3 * back * at * at)) + (End * (at * at * at));
                if (inside.Contains(on))
                {
                    return true;
                }
            }
            return false;
        }
        for (int at = 1; at < Points.Count; at++)
        {
            if (new Rect(Points[at - 1], Points[at]).Normalize().Intersects(inside))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>An edge between two nodes of a graph, drawn one way wherever a graph is (<see cref="GraphPicture{TNode}"/>: the
/// Aspire graph, the dependency map, a class diagram, a schema's diagram): run the one way <see cref="WayOf"/> lays (or
/// a layout's own, a schema's lanes), and its head's sides drawn back from the end along its last stretch, the head open,
/// filled or a hollow triangle.</summary>
public static partial class GraphEdges
{
    /// <summary>How long a head's sides run back from the end.</summary>
    private const double HeadLength = 7;

    /// <summary>How far a head's sides stand apart, for each of their length.</summary>
    private const double HeadSpread = 0.55;

    /// <summary>How round a route's corners are, at most.</summary>
    private const double Corner = Gaps.Normal;

    /// <summary>An edge along its way: its curve, or its runs, each corner rounded as far as the runs beside it allow.</summary>
    public static void Draw(DrawingContext context, IPen pen, EdgeWay way)
    {
        StreamGeometry drawn = new();
        using (StreamGeometryContext draw = drawn.Open())
        {
            draw.BeginFigure(way.Start, false);
            if (way.Curved)
            {
                draw.CubicBezierTo(way.Points[1], way.Points[2], way.End);
            }
            else
            {
                for (int at = 1; at < way.Points.Count - 1; at++)
                {
                    Point before = way.Points[at - 1];
                    Point corner = way.Points[at];
                    Point after = way.Points[at + 1];
                    double round = Math.Min(Corner, Math.Min(Length(corner - before), Length(after - corner)) / 2);
                    draw.LineTo(corner + (Unit(before - corner) * round));
                    draw.QuadraticBezierTo(corner, corner + (Unit(after - corner) * round));
                }
                draw.LineTo(way.End);
            }
            draw.EndFigure(false);
        }
        context.DrawGeometry(null, pen, drawn);
    }

    /// <summary>A way moved aside by <paramref name="by"/>, as a second edge between the same two boxes runs beside the
    /// first: its ends along their sides, its corners across both its runs.</summary>
    public static EdgeWay Beside(EdgeWay way, double by) => new(
        [.. way.Points.Select((point, at) => point + (at == 0 || at == way.Points.Count - 1 || way.Curved ? Along(way, at, by) : new Vector(by, by)))], way.Curved);

    /// <summary>How an end of a way, or a curve's bend, moves aside: along the side of the box it stands at.</summary>
    private static Vector Along(EdgeWay way, int at, double by)
    {
        Point end = at < way.Points.Count / 2 ? way.Start : way.End;
        Point next = at < way.Points.Count / 2 ? way.Points[1] : way.Before;
        return Math.Abs(next.X - end.X) >= Math.Abs(next.Y - end.Y) ? new Vector(0, by) : new Vector(by, 0);
    }

    private static double Length(Vector run) => Math.Sqrt((run.X * run.X) + (run.Y * run.Y));

    private static Vector Unit(Vector run) => Length(run) is > 0 and double length ? run / length : default;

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
    /// where they overlap across and <paramref name="roundSides"/> holds; a curve where it crosses no box of <paramref name="standing"/>,
    /// else through the gaps between them (<see cref="Routed"/>), only across a frame of <paramref name="frames"/>.</summary>
    public static EdgeWay WayOf(Rect from, Rect to, double startY, double endY, bool fromRow, bool roundSides, IEnumerable<Rect> standing,
        IEnumerable<Rect>? frames = null)
    {
        Point start;
        Point end;
        Vector bend;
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
            return new EdgeWay([start, new Point(side, start.Y), new Point(side, end.Y), end], Curved: true);
        }
        else
        {
            bool right = to.X >= from.Right;
            start = new Point(right ? from.Right : from.X, startY);
            end = new Point(right ? to.X : to.Right, endY);
            bend = new Vector(right ? Math.Max(16, (end.X - start.X) / 2) : -Math.Max(16, (start.X - end.X) / 2), 0);
        }
        EdgeWay curve = new([start, start + bend, end - bend, end], Curved: true);
        Rect[] others = [.. standing];
        if (!others.Any(curve.Crosses))
        {
            return curve;
        }
        Vector heading = Unit(bend);
        return Routed(start, heading, end, heading, [from, to, .. others], [.. frames ?? []]) ?? curve;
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
