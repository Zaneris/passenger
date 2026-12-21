using Avalonia;

namespace Passenger.App;

/// <summary>An edge's route through the gaps between a graph's boxes, where a curve would cross one: straight runs along
/// the lines the boxes' sides make, each a margin out from a box, found as the shortest with the fewest turns (A* over that
/// grid of lines), out of its start and into its end square to their boxes, and never past what the boxes span but by a
/// margin, so a route stays in the drawing whatever stands in its way.</summary>
public static partial class GraphEdges
{
    /// <summary>How far a route keeps from a box.</summary>
    private const double Margin = Gaps.Normal;

    /// <summary>What a turn costs a route beside its length, so it takes a longer way before an extra turn.</summary>
    private const double Turn = Gaps.Page * 2;

    /// <summary>A route from <paramref name="start"/>, leaving it along <paramref name="leaving"/>, to <paramref name="end"/>,
    /// reaching it along <paramref name="reaching"/>, round every box of <paramref name="boxes"/> (its own two among them),
    /// a box beside an end kept only as far off as leaves the end room; null where none goes, or an end touches a box.</summary>
    private static EdgeWay? Routed(Point start, Vector leaving, Point end, Vector reaching, IReadOnlyList<Rect> boxes)
    {
        Point first = start + (leaving * Margin);
        Point last = end - (reaching * Margin);
        double[] margins = [.. boxes.Select(box => Math.Min(Margin, Math.Min(Outside(box, first), Outside(box, last))))];
        if (margins.Any(margin => margin <= 0))
        {
            return null;
        }
        Rect[] kept = [.. boxes.Select((box, at) => box.Inflate(margins[at]))];
        // The boxes' own margins bound the grid, so a route never runs past them.
        Rect frame = kept.Aggregate(new Rect(first, last), (all, box) => all.Union(box));
        double[] xs = Lines([frame.X, frame.Right, first.X, last.X, .. kept.SelectMany(box => (double[])[box.X, box.Right])]);
        double[] ys = Lines([frame.Y, frame.Bottom, first.Y, last.Y, .. kept.SelectMany(box => (double[])[box.Y, box.Bottom])]);
        Grid grid = new(xs, ys, kept);
        if (grid.Shortest(Array.BinarySearch(xs, first.X), Array.BinarySearch(ys, first.Y), Heading(leaving),
            Array.BinarySearch(xs, last.X), Array.BinarySearch(ys, last.Y), Heading(reaching)) is not { } corners)
        {
            return null;
        }
        List<Point> points = [start, first];
        foreach (Point corner in corners.Skip(1).SkipLast(1))
        {
            points.Add(corner);
        }
        points.Add(last);
        points.Add(end);
        return new EdgeWay(Straightened(points), Curved: false);
    }

    /// <summary>Routes laid together with those that run along one line over a stretch moved apart across it, each a lane of
    /// its own within the margin they keep from the boxes, so none hides another; their ends stay where they are, and a
    /// curve as it is.</summary>
    public static IReadOnlyList<EdgeWay> Spread(IReadOnlyList<EdgeWay> ways)
    {
        double[][] xs = [.. ways.Select(way => way.Points.Select(point => point.X).ToArray())];
        double[][] ys = [.. ways.Select(way => way.Points.Select(point => point.Y).ToArray())];
        // Each run between two of a route's turns, its ends' own runs out of and into its boxes kept where they are.
        List<Run> runs = [];
        for (int way = 0; way < ways.Count; way++)
        {
            IReadOnlyList<Point> points = ways[way].Points;
            for (int at = 1; !ways[way].Curved && at < points.Count - 2; at++)
            {
                bool across = points[at].Y == points[at + 1].Y;
                (double from, double to) = across ? (points[at].X, points[at + 1].X) : (points[at].Y, points[at + 1].Y);
                runs.Add(new Run(way, at, across, across ? points[at].Y : points[at].X, Math.Min(from, to), Math.Max(from, to)));
            }
        }
        foreach (IGrouping<(bool, double), Run> line in runs.GroupBy(run => (run.Across, run.Line)))
        {
            List<Run> sorted = [.. line.OrderBy(run => run.From).ThenBy(run => run.Way)];
            for (int first = 0; first < sorted.Count;)
            {
                int last = first;
                double reach = sorted[first].To;
                while (last + 1 < sorted.Count && sorted[last + 1].From < reach)
                {
                    reach = Math.Max(reach, sorted[++last].To);
                }
                int count = last - first + 1;
                double lane = Math.Min(Gaps.Tight, 2 * Margin / count);
                for (int at = first; at <= last; at++)
                {
                    double by = (at - first - ((count - 1) / 2.0)) * lane;
                    double[] moved = sorted[at].Across ? ys[sorted[at].Way] : xs[sorted[at].Way];
                    moved[sorted[at].At] += by;
                    moved[sorted[at].At + 1] += by;
                }
                first = last + 1;
            }
        }
        return [.. ways.Select((way, at) => way.Curved ? way : new EdgeWay([.. xs[at].Zip(ys[at], (x, y) => new Point(x, y))], Curved: false))];
    }

    /// <summary>A run of a route: its way, where it starts among the way's points, whether it runs across or down, the line
    /// it runs along and the stretch of it it takes.</summary>
    private readonly record struct Run(int Way, int At, bool Across, double Line, double From, double To);

    /// <summary>How far a point stands out of a box, along whichever way it stands further: none or less where it is inside.</summary>
    private static double Outside(Rect box, Point point) => Math.Max(Math.Max(box.X - point.X, point.X - box.Right), Math.Max(box.Y - point.Y, point.Y - box.Bottom));

    /// <summary>The lines a grid takes, each once, in order.</summary>
    private static double[] Lines(IEnumerable<double> at) => [.. at.Distinct().Order()];

    /// <summary>A heading, one along a grid's lines, as a grid's step: 0 right, 1 left, 2 down, 3 up.</summary>
    private static int Heading(Vector along) => along.X > 0 ? 0 : along.X < 0 ? 1 : along.Y > 0 ? 2 : 3;

    /// <summary>A route's points with those that turn nothing left out.</summary>
    private static List<Point> Straightened(List<Point> points)
    {
        List<Point> kept = [points[0]];
        for (int at = 1; at < points.Count - 1; at++)
        {
            Point before = kept[^1];
            Point after = points[at + 1];
            bool straight = (before.X == points[at].X && points[at].X == after.X) || (before.Y == points[at].Y && points[at].Y == after.Y);
            if (!straight && points[at] != before)
            {
                kept.Add(points[at]);
            }
        }
        kept.Add(points[^1]);
        return kept;
    }

    /// <summary>The lines through the boxes' margins as a grid: which of its points and runs a box's margin holds, and the
    /// shortest way along it.</summary>
    private sealed class Grid
    {
        private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];

        private readonly double[] xs;
        private readonly double[] ys;
        private readonly bool[,] held;
        private readonly bool[,] across;
        private readonly bool[,] down;

        public Grid(double[] xs, double[] ys, IReadOnlyList<Rect> kept)
        {
            this.xs = xs;
            this.ys = ys;
            held = new bool[xs.Length, ys.Length];
            across = new bool[xs.Length, ys.Length];
            down = new bool[xs.Length, ys.Length];
            foreach (Rect box in kept)
            {
                // The lines strictly inside a box's margin, and those from its sides in.
                (int left, int right) = (Array.BinarySearch(xs, box.X), Array.BinarySearch(xs, box.Right));
                (int top, int bottom) = (Array.BinarySearch(ys, box.Y), Array.BinarySearch(ys, box.Bottom));
                for (int x = left; x <= right; x++)
                {
                    for (int y = top; y <= bottom; y++)
                    {
                        held[x, y] |= x > left && x < right && y > top && y < bottom;
                        across[x, y] |= x < right && y > top && y < bottom;
                        down[x, y] |= y < bottom && x > left && x < right;
                    }
                }
            }
        }

        /// <summary>The grid's points along the shortest way from one point, leaving along a heading, to another, reached
        /// along one, each turn costing <see cref="Turn"/>; null where none goes.</summary>
        public List<Point>? Shortest(int fromX, int fromY, int leaving, int toX, int toY, int reaching)
        {
            int width = xs.Length;
            int height = ys.Length;
            double[] cost = new double[width * height * 4];
            int[] came = new int[cost.Length];
            Array.Fill(cost, double.MaxValue);
            Array.Fill(came, -1);
            PriorityQueue<int, double> open = new();
            int first = State(fromX, fromY, leaving);
            cost[first] = 0;
            open.Enqueue(first, Guess(fromX, fromY));
            while (open.TryDequeue(out int state, out _))
            {
                (int x, int y, int heading) = (state / 4 % width, state / 4 / width, state % 4);
                if (x == toX && y == toY)
                {
                    return Walk(state, came);
                }
                for (int step = 0; step < 4; step++)
                {
                    (int nextX, int nextY) = (x + Steps[step].X, y + Steps[step].Y);
                    if (nextX < 0 || nextY < 0 || nextX >= width || nextY >= height || held[nextX, nextY] || Blocked(x, y, step))
                    {
                        continue;
                    }
                    double length = Math.Abs(xs[nextX] - xs[x]) + Math.Abs(ys[nextY] - ys[y]);
                    // Reaching the end along another heading than its last run's turns there too.
                    double reached = cost[state] + length + (step == heading ? 0 : Turn) + (nextX == toX && nextY == toY && step != reaching ? Turn : 0);
                    int next = State(nextX, nextY, step);
                    if (reached < cost[next])
                    {
                        cost[next] = reached;
                        came[next] = state;
                        open.Enqueue(next, reached + Guess(nextX, nextY));
                    }
                }
            }
            return null;

            int State(int x, int y, int heading) => (((y * width) + x) * 4) + heading;

            double Guess(int x, int y) => Math.Abs(xs[toX] - xs[x]) + Math.Abs(ys[toY] - ys[y]);
        }

        /// <summary>Whether the run from a point by a step crosses a box's margin.</summary>
        private bool Blocked(int x, int y, int step) => step switch
        {
            0 => across[x, y],
            1 => across[x - 1, y],
            2 => down[x, y],
            _ => down[x, y - 1],
        };

        /// <summary>The grid's points a state was reached through, from the first.</summary>
        private List<Point> Walk(int state, int[] came)
        {
            List<Point> points = [];
            for (int at = state; at >= 0; at = came[at])
            {
                points.Add(new Point(xs[at / 4 % xs.Length], ys[at / 4 / xs.Length]));
            }
            points.Reverse();
            return points;
        }
    }
}
