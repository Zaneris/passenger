namespace Passenger.App;

/// <summary>A graph's node's box in the graph's own units, as the arrow keys step between them (<see cref="GraphNodes"/>).</summary>
public readonly record struct GraphBox(double X, double Y, double Width, double Height)
{
    public double MiddleX => X + (Width / 2);

    public double MiddleY => Y + (Height / 2);
}

/// <summary>How the arrow keys step between a graph's nodes (<see cref="GraphPicture{TNode}"/>).</summary>
public static class GraphNodes
{
    /// <summary>The node nearest <paramref name="from"/> the way an arrow points, the nearer ahead the better and those
    /// aside counting twice; the first in reading order where none is chosen, none where none lies that way.</summary>
    public static TNode? Toward<TNode>(IReadOnlyList<(TNode Node, GraphBox Box)> placed, TNode? from, int across, int down)
        where TNode : notnull
    {
        int at = from is null ? -1 : placed.ToList().FindIndex(p => EqualityComparer<TNode>.Default.Equals(p.Node, from));
        if (at < 0)
        {
            return placed.OrderBy(p => p.Box.Y).ThenBy(p => p.Box.X).Select(p => p.Node).FirstOrDefault();
        }
        GraphBox start = placed[at].Box;
        TNode? best = default;
        double nearest = double.MaxValue;
        foreach ((TNode node, GraphBox box) in placed)
        {
            double ahead = ((box.MiddleX - start.MiddleX) * across) + ((box.MiddleY - start.MiddleY) * down);
            double aside = Math.Abs(across != 0 ? box.MiddleY - start.MiddleY : box.MiddleX - start.MiddleX);
            if (EqualityComparer<TNode>.Default.Equals(node, from) || ahead <= 0 || ahead + (2 * aside) >= nearest)
            {
                continue;
            }
            best = node;
            nearest = ahead + (2 * aside);
        }
        return best;
    }
}
